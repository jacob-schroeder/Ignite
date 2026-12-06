using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using Ignite.Models.Profiles;

namespace Ignite.ModelHosting.Background;

/// <summary>Connects a launcher window to the background process that owns the running server.</summary>
public sealed class ModelHostClient(string dataDirectory, Func<ProcessStartInfo> createHostStartInfo) : IAsyncDisposable
{
    private static readonly ModelServerStatus Stopped = new("Stopped", null, null);
    private readonly string pipeName = ModelHostProtocol.PipeName(dataDirectory);
    private readonly SemaphoreSlim requests = new(1);
    private readonly CancellationTokenSource disconnect = new();
    private readonly object sync = new();
    private readonly TaskCompletionSource initialized = NewSignal();
    private TaskCompletionSource statusChanged = NewSignal();
    private volatile ModelServerStatus status = Stopped;
    private Task? monitoring;
    private Task? teardown;
    private bool closing;

    public ModelServerStatus Status => status;
    public event Action? Changed;

    public Task InitializeAsync()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            monitoring ??= MonitorAsync(disconnect.Token);
            return initialized.Task;
        }
    }

    public async Task StartAsync(LaunchProfile profile)
    {
        await CommandAsync("Start", profile).ConfigureAwait(false);
        while (true)
        {
            Task changed;
            lock (sync)
            {
                if (closing || status.State != "Starting" || status.Profile?.MatchesLaunch(profile) != true) return;
                changed = statusChanged.Task;
            }
            await changed.ConfigureAwait(false);
        }
    }

    public Task StopAsync() => CommandAsync("Stop", null);

    private async Task CommandAsync(string command, LaunchProfile? profile)
    {
        Task turn;
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            turn = requests.WaitAsync();
            monitoring ??= MonitorAsync(disconnect.Token);
        }
        await turn.ConfigureAwait(false);
        try
        {
            // A window closing after Start must still deliver the command. Only the
            // bounded handoff runs here; the host owns warmup and model lifetime.
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            Publish(await SubmitAsync(command, profile, timeout.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException ex)
        {
            throw new TimeoutException($"The Ignite background host timed out handling {command}.", ex);
        }
        finally { requests.Release(); }
    }

    private async Task<ModelServerStatus> SubmitAsync(string command, LaunchProfile? profile, CancellationToken token)
    {
        using var existing = await ConnectAsync(150, token).ConfigureAwait(false);
        if (existing is not null)
        {
            try { return await ModelHostProtocol.SendAsync(existing, command, profile, token).ConfigureAwait(false); }
            catch (IOException) when (command == "Start" && !token.IsCancellationRequested)
            {
                // An idle host can retire between connection and acknowledgement.
                // If it survived, avoid replaying Start over a newer command from another window.
                using var probe = await ConnectAsync(250, token).ConfigureAwait(false);
                if (probe is not null)
                {
                    var current = await ModelHostProtocol.SendAsync(probe, "Status", null, token).ConfigureAwait(false);
                    if (current.Profile?.MatchesLaunch(profile!) == true) return current;
                    throw;
                }
            }
        }
        if (command == "Stop") return Stopped;
        ModelHostLauncher.Start(createHostStartInfo());
        using var host = await ConnectAsync(10_000, token).ConfigureAwait(false)
            ?? throw new TimeoutException("The Ignite background host did not start within ten seconds.");
        return await ModelHostProtocol.SendAsync(host, command, profile, token).ConfigureAwait(false);
    }

    private async Task<NamedPipeClientStream?> ConnectAsync(int milliseconds, CancellationToken token)
    {
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            await pipe.ConnectAsync(milliseconds, token).ConfigureAwait(false);
            return pipe;
        }
        catch (TimeoutException) { pipe.Dispose(); return null; }
        catch { pipe.Dispose(); throw; }
    }

    private async Task MonitorAsync(CancellationToken token)
    {
        try
        {
            while (true)
            {
                await requests.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    using var pipe = await ConnectAsync(120, token).ConfigureAwait(false);
                    if (pipe is not null)
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                        timeout.CancelAfter(TimeSpan.FromSeconds(3));
                        Publish(await ModelHostProtocol.SendAsync(pipe, "Status", null, timeout.Token).ConfigureAwait(false));
                    }
                    else if (status.State != "Error") Publish(Stopped);
                }
                catch (Exception ex) when (ex is IOException or OperationCanceledException or
                    UnauthorizedAccessException or InvalidDataException or JsonException or InvalidOperationException)
                {
                    if (token.IsCancellationRequested) return;
                    Publish(new ModelServerStatus("Error", status.Profile, $"Could not read the background host status. {ex.Message}"));
                }
                finally { requests.Release(); }
                initialized.TrySetResult();
                await Task.Delay(status.State == "Starting" ? 300 : 1000, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { initialized.TrySetResult(); }
    }

    private void Publish(ModelServerStatus next)
    {
        lock (sync)
        {
            if (status == next) return;
            status = next;
            statusChanged.TrySetResult();
            statusChanged = NewSignal();
        }
        Changed?.Invoke();
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ValueTask DisposeAsync()
    {
        lock (sync)
        {
            if (teardown == null)
            {
                closing = true;
                statusChanged.TrySetResult();
                teardown = DisconnectAsync();
            }
            return new ValueTask(teardown);
        }
    }

    private async Task DisconnectAsync()
    {
        await disconnect.CancelAsync().ConfigureAwait(false);
        if (monitoring is not null) await monitoring.ConfigureAwait(false);
        // Every command issued before closing already holds or has queued for this gate.
        await requests.WaitAsync().ConfigureAwait(false);
        requests.Release();
        requests.Dispose();
        disconnect.Dispose();
    }
}

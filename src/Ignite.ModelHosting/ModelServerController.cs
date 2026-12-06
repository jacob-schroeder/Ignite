using System.Diagnostics;
using Ignite.Models.Profiles;
using Ignite.ModelHosting.Harnesses;
using Ignite.ModelHosting.Processes;

namespace Ignite.ModelHosting;

public sealed class ModelServerController(IModelServerBackend backend) : IAsyncDisposable
{
    private volatile ModelServerStatus snapshot = new("Stopped", null, null);
    public ModelServerStatus Status => snapshot;
    public string State => snapshot.State;
    public string? ProfileId => snapshot.Profile?.Id;
    public string? Error => snapshot.Error;
    public event Action? Changed;

    private readonly SemaphoreSlim commands = new(1);
    private CancellationTokenSource? stop;
    private Task lifetime = Task.CompletedTask;
    private TaskCompletionSource? startup;
    private bool disposed;

    public Task StartAsync(LaunchProfile profile) => StartAsync(profile, waitForReady: true);

    // The host acknowledges the command once it owns the launch. Readiness progresses
    // independently so disconnecting the requesting window cannot cancel model warmup.
    internal async Task StartAsync(LaunchProfile profile, bool waitForReady)
    {
        Task started;
        await commands.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var current = snapshot;
            if (current.Profile?.MatchesLaunch(profile) != true || current.State is not ("Starting" or "Ready"))
            {
                await EndLifetimeAsync().ConfigureAwait(false);
                stop = new CancellationTokenSource();
                startup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Publish("Starting", profile);
                lifetime = ServeAsync(profile, startup, stop.Token);
            }
            started = startup!.Task;
        }
        finally { commands.Release(); }
        if (waitForReady) await started.ConfigureAwait(false);
    }

    public async Task StopAsync()
    {
        await commands.WaitAsync().ConfigureAwait(false);
        try
        {
            await EndLifetimeAsync().ConfigureAwait(false);
            Publish("Stopped", null);
        }
        finally { commands.Release(); }
    }

    private async Task EndLifetimeAsync()
    {
        if (stop is null) return;
        await stop.CancelAsync().ConfigureAwait(false);
        await lifetime.ConfigureAwait(false);
        stop.Dispose();
        stop = null;
    }

    private void Publish(string state, LaunchProfile? profile, string? error = null)
    {
        var next = new ModelServerStatus(state, profile, error);
        if (snapshot == next) return;
        snapshot = next;
        Changed?.Invoke();
    }

    private async Task ServeAsync(LaunchProfile profile, TaskCompletionSource started, CancellationToken token)
    {
        Process? process = null;
        string? failure = null;
        var output = new ProcessOutputTail();
        try
        {
            var info = backend.CreateStartInfo(profile);
            HarnessEndpoint.EnsurePortAvailable();
            token.ThrowIfCancellationRequested();
            process = Process.Start(info) ?? throw new InvalidOperationException($"{backend.Name} could not start.");
            process.OutputDataReceived += output.Receive;
            process.ErrorDataReceived += output.Receive;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            var exit = process.WaitForExitAsync();
            var waiting = Stopwatch.StartNew();

            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (exit.IsCompleted)
                {
                    await exit.ConfigureAwait(false);
                    throw new InvalidOperationException($"{backend.Name} exited (code {process.ExitCode}). {output.Recent()}".TrimEnd());
                }

                var ready = await backend.IsReadyAsync(profile.ModelId, process.Id, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (ready)
                {
                    Publish("Ready", profile);
                    started.TrySetResult();
                    waiting.Restart();
                }
                else
                {
                    Publish("Starting", profile);
                    if (waiting.Elapsed > TimeSpan.FromMinutes(8))
                        throw new TimeoutException($"{backend.Name} did not report readiness within eight minutes. {output.Recent()}".TrimEnd());
                }

                await Task.WhenAny(exit, Task.Delay(ready ? 1600 : 400, token)).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) { failure = e.Message; }
        finally
        {
            if (process is not null)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        Publish("Stopping", profile);
                        await ServerProcessShutdown.TerminateAsync(process).ConfigureAwait(false);
                    }
                }
                catch (Exception e) { failure = $"Could not stop {backend.Name} (PID {process.Id}): {e.Message}"; }
                finally { process.Dispose(); }
            }

            if (failure is null) Publish("Stopped", null);
            else Publish("Error", profile, failure);
            started.TrySetResult();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await commands.WaitAsync().ConfigureAwait(false);
        try
        {
            if (disposed) return;
            disposed = true;
            await EndLifetimeAsync().ConfigureAwait(false);
            backend.Dispose();
        }
        finally { commands.Release(); }
    }
}

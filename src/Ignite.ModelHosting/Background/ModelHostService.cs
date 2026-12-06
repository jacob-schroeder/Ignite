using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using Ignite.ModelHosting.Splash;
using static Ignite.ModelHosting.Background.ModelHostProtocol;

namespace Ignite.ModelHosting.Background;

public static class ModelHostService
{
    // Gives a newly spawned client time to connect, and keeps terminal errors readable for a short interval.
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Headless executable entry point. Owns the backend and its output pipes independently of any window.</summary>
    public static async Task RunAsync(string dataDirectory)
    {
        using var hangup = BackgroundProcess.Detach();
        var pipeName = PipeName(dataDirectory);
        // Keep a handle, without acquiring thread-affine mutex ownership across async continuations.
        using var instance = new Mutex(false, pipeName,
            new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false }, out bool first);
        if (!first) return;

        using var shutdown = new CancellationTokenSource();
        using var terminate = OperatingSystem.IsWindows() ? null : PosixSignalRegistration.Create(PosixSignal.SIGTERM, signal =>
        {
            signal.Cancel = true;
            shutdown.Cancel();
        });
        await using var server = new ModelServerController(new SplashBackend(dataDirectory));
        await ListenAsync(pipeName, server, shutdown.Token).ConfigureAwait(false);
    }

    private static async Task ListenAsync(string pipeName, ModelServerController server, CancellationToken shutdown)
    {
        NamedPipeServerStream Listen() => new(pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

        long changedAt = Stopwatch.GetTimestamp();
        void Changed() => Interlocked.Exchange(ref changedAt, Stopwatch.GetTimestamp());
        server.Changed += Changed;
        var requests = new List<Task>();
        using var closing = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        var tick = timer.WaitForNextTickAsync(closing.Token).AsTask();
        var listener = Listen();
        Task accept = listener.WaitForConnectionAsync(closing.Token);
        try
        {
            while (!shutdown.IsCancellationRequested)
            {
                await Task.WhenAny(accept, tick).ConfigureAwait(false);
                requests.RemoveAll(request => request.IsCompletedSuccessfully);
                if (accept.IsCompleted)
                {
                    await accept.ConfigureAwait(false);
                    var connected = listener;
                    listener = Listen();
                    accept = listener.WaitForConnectionAsync(closing.Token);
                    requests.Add(HandleAsync(connected, server, closing.Token));
                }

                if (tick.IsCompleted)
                {
                    await tick.ConfigureAwait(false);
                    if (requests.Count == 0 && server.State is ("Stopped" or "Error") &&
                        Stopwatch.GetElapsedTime(Interlocked.Read(ref changedAt)) >= IdleTimeout) break;
                    tick = timer.WaitForNextTickAsync(closing.Token).AsTask();
                }
            }
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
        finally
        {
            server.Changed -= Changed;
            await closing.CancelAsync().ConfigureAwait(false);
            listener.Dispose();
            await Task.WhenAll(requests).ConfigureAwait(false);
        }
    }

    private static async Task HandleAsync(NamedPipeServerStream pipe, ModelServerController server, CancellationToken shutdown)
    {
        using (pipe)
        {
            try
            {
                using var readDeadline = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
                readDeadline.CancelAfter(TimeSpan.FromSeconds(5));
                var request = await ReadAsync<Request>(pipe, readDeadline.Token).ConfigureAwait(false);
                Response response;
                try
                {
                    switch (request.Command)
                    {
                        case "Status": break;
                        case "Start":
                            if (!IsValidProfile(request.Profile)) throw new InvalidDataException("Invalid launch profile.");
                            await server.StartAsync(request.Profile!, waitForReady: false).ConfigureAwait(false);
                            break;
                        case "Stop":
                            await server.StopAsync().ConfigureAwait(false);
                            break;
                        default: throw new InvalidDataException("Unknown or incomplete model host command.");
                    }
                    response = new Response(server.Status, null);
                }
                catch (Exception ex) { response = new Response(null, ex.Message); }
                using var writeDeadline = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
                writeDeadline.CancelAfter(TimeSpan.FromSeconds(5));
                await WriteAsync(pipe, response, writeDeadline.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException or JsonException)
            {
                // Disconnecting a window never cancels an already submitted server operation.
            }
        }
    }
}

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Ignite.ModelHosting.Processes;

internal static class ServerProcessShutdown
{
    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int SendSignal(int pid, int signal);

    internal static async Task TerminateAsync(Process process)
    {
        try
        {
            if (OperatingSystem.IsWindows()) process.CloseMainWindow();
            else if (SendSignal(process.Id, 15) == -1 && !process.HasExited)
                throw new Win32Exception(Marshal.GetLastPInvokeError());

            using var graceful = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            try { await process.WaitForExitAsync(graceful.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().ConfigureAwait(false);
            }
        }
        catch (InvalidOperationException) when (process.HasExited) { }
    }
}

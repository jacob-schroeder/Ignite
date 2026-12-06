using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Ignite.ModelHosting.Background;

internal static class BackgroundProcess
{
    [DllImport("libc", EntryPoint = "setsid", SetLastError = true)]
    private static extern int CreateSession();

    [DllImport("libc", EntryPoint = "dup2", SetLastError = true)]
    private static extern int DuplicateFileDescriptor(int source, int target);

    internal static IDisposable? Detach()
    {
        if (OperatingSystem.IsWindows()) return null;
        // A process already leading its group cannot create a new session. In either
        // case closing the originating terminal must not stop an active model.
        var hangup = CreateSession() < 0
            ? PosixSignalRegistration.Create(PosixSignal.SIGHUP, signal => signal.Cancel = true)
            : null;
        using var device = File.OpenHandle("/dev/null", FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        var fd = device.DangerousGetHandle().ToInt32();
        for (var target = 0; target <= 2; target++)
            if (DuplicateFileDescriptor(fd, target) == -1) throw new Win32Exception(Marshal.GetLastPInvokeError());
        if (fd <= 2) device.SetHandleAsInvalid();
        return hangup;
    }
}

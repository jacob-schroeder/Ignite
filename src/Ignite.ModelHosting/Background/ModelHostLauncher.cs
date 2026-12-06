using System.Diagnostics;

namespace Ignite.ModelHosting.Background;

internal static class ModelHostLauncher
{
    internal static void Start(ProcessStartInfo command)
    {
        command.UseShellExecute = false;
        command.CreateNoWindow = true;
        // Independent handles allow an IDE or terminal to observe the UI exit
        // without waiting for the background host to close inherited pipes.
        command.RedirectStandardInput = true;
        command.RedirectStandardOutput = true;
        command.RedirectStandardError = true;

        using var process = Process.Start(command) ?? throw new InvalidOperationException("The Ignite background host could not start.");
        process.StandardInput.Close();
        process.StandardOutput.Close();
        process.StandardError.Close();
    }
}

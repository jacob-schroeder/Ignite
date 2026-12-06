using System.Diagnostics;
using Avalonia;
using Ignite.ModelHosting.Background;
using Ignite.ModelLibrary.Storage;

namespace Ignite.Desktop.Startup;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args is ["--model-host"])
        {
            ModelHostService.RunAsync(IgniteDataDirectory.DefaultPath).GetAwaiter().GetResult();
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    internal static ProcessStartInfo CreateModelHostStartInfo()
    {
        var assembly = typeof(Program).Assembly.Location;
        var appHost = Path.ChangeExtension(assembly, OperatingSystem.IsWindows() ? ".exe" : null);
        ProcessStartInfo info;
        if (File.Exists(appHost))
            info = new ProcessStartInfo(appHost);
        else
        {
            // Framework-dependent launches can contain just the DLL beside the calling application.
            info = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet");
            info.ArgumentList.Add(assembly);
        }
        info.ArgumentList.Add("--model-host");
        return info;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect();
}

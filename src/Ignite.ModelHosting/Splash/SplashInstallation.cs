using System.Runtime.InteropServices;

namespace Ignite.ModelHosting.Splash;

internal sealed class SplashInstallation(string dataDirectory)
{
    private static string? ConfiguredPrefillLauncher =>
        Environment.GetEnvironmentVariable("IGNITE_PREFILL_LAUNCHER") is { Length: > 0 } value ? value : null;

    internal string PrefillLauncher => ConfiguredPrefillLauncher ?? Path.Combine(dataDirectory, "prefill", "serve.sh");

    private static string? ConfiguredDecodeLauncher =>
        Environment.GetEnvironmentVariable("IGNITE_DECODE_LAUNCHER") is { Length: > 0 } value ? value : null;

    internal string DecodeLauncher => ConfiguredDecodeLauncher ?? Path.Combine(dataDirectory, "decode", "serve.sh");

    internal bool DecodeAvailable => AppleSiliconEngineAvailable(DecodeLauncher, ConfiguredDecodeLauncher, "copy/candidate");

    private static string? ConfiguredCombinedLauncher =>
        Environment.GetEnvironmentVariable("IGNITE_COMBINED_LAUNCHER") is { Length: > 0 } value ? value : null;

    internal string CombinedLauncher => ConfiguredCombinedLauncher ?? Path.Combine(dataDirectory, "combined", "serve.sh");
    internal bool CombinedAvailable => AppleSiliconEngineAvailable(CombinedLauncher, ConfiguredCombinedLauncher, "host", needsCacheShader: true);

    private static bool AppleSiliconEngineAvailable(string launcher, string? configuredLauncher, string buildName, bool needsCacheShader = false)
    {
        if (!OperatingSystem.IsMacOS() || RuntimeInformation.OSArchitecture != Architecture.Arm64 || !IsExecutable(launcher))
            return false;
        if (configuredLauncher is not null) return true;
        var build = Path.Combine(Path.GetDirectoryName(launcher)!, ".build", buildName, "build");
        return IsExecutable(Path.Combine(build, "splash")) && File.Exists(Path.Combine(build, "splash.metallib"))
            && File.Exists(Path.Combine(build, "host-step.metallib"))
            && (!needsCacheShader || File.Exists(Path.Combine(build, "half_cache.metal")));
    }

    private static bool IsExecutable(string path)
    {
        if (OperatingSystem.IsWindows() || !File.Exists(path)) return false;
        try
        {
            const UnixFileMode execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
            return (File.GetUnixFileMode(path) & execute) != 0;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    internal bool PrefillAvailable
    {
        get
        {
            var launcher = PrefillLauncher;
            if (!File.Exists(launcher)) return false;
            if (ConfiguredPrefillLauncher is not null) return true;
            var build = Path.Combine(Path.GetDirectoryName(launcher)!, ".build", "candidate", "build");
            return File.Exists(Path.Combine(build, "splash")) && File.Exists(Path.Combine(build, "splash.metallib"))
                && File.Exists(Path.Combine(build, "host-step.metallib"));
        }
    }

    internal static string FindSplash()
    {
        var configured = Environment.GetEnvironmentVariable("IGNITE_SPLASH_PATH");
        if (!string.IsNullOrWhiteSpace(configured))
            return File.Exists(configured) ? configured : throw new FileNotFoundException($"Splash executable missing: {configured}");

        var executable = OperatingSystem.IsWindows() ? "splash.exe" : "splash";
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator,
            StringSplitOptions.RemoveEmptyEntries).Concat(["/opt/homebrew/bin", "/usr/local/bin"]);
        var found = dirs.Where(Path.IsPathFullyQualified).Select(dir => Path.Combine(dir, executable)).FirstOrDefault(File.Exists);
        return found ?? throw new FileNotFoundException("Splash is unavailable. Install the Splash runtime or set IGNITE_SPLASH_PATH to its executable.");
    }
}

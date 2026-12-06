using System.Diagnostics;
using System.Globalization;
using Ignite.Models.Profiles;
using Ignite.ModelHosting.Harnesses;

namespace Ignite.ModelHosting.Splash;

internal static class SplashLaunchCommand
{
    internal static ProcessStartInfo Create(LaunchProfile profile, SplashInstallation installation)
    {
        var executable = profile.Engine switch
        {
            "Splash" => SplashInstallation.FindSplash(),
            "Prefill" when installation.PrefillAvailable => installation.PrefillLauncher,
            "Prefill" => throw new FileNotFoundException("The prefill launcher or its built engine is missing.", installation.PrefillLauncher),
            "Decode" or "Combined" when !profile.Prepared || profile.Format != "GGUF" || profile.ModelId != LaunchPreset.DecodeModelId
                => throw new NotSupportedException($"The {profile.Engine} engine requires the prepared Qwen4 UD-Q6_K model."),
            "Combined" when installation.CombinedAvailable => installation.CombinedLauncher,
            "Combined" => throw new FileNotFoundException("The combined Q6 launcher or its Apple Silicon engine is unavailable.", installation.CombinedLauncher),
            "Decode" when installation.DecodeAvailable => installation.DecodeLauncher,
            "Decode" => throw new FileNotFoundException("The Q6 decode launcher or its Apple Silicon engine is unavailable.", installation.DecodeLauncher),
            _ => throw new NotSupportedException($"Splash cannot launch the configured engine '{profile.Engine}'.")
        };
        if (profile.ContextSize < 0 || profile.ContextSize > LaunchProfileRules.MaxContextSize)
            throw new ArgumentOutOfRangeException(nameof(profile), $"Splash accepts up to {LaunchProfileRules.MaxContextSize:N0} context tokens.");

        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        void Add(params string[] args)
        {
            foreach (var arg in args) info.ArgumentList.Add(arg);
        }

        if (profile.Engine == "Splash") Add("serve");
        Add("--offline", "--host", HarnessEndpoint.Host, "--port", HarnessEndpoint.Port.ToString(CultureInfo.InvariantCulture),
            "--served-model-name", HarnessEndpoint.Alias, "--announce-served-name", "--model", profile.ModelId);

        if (profile.LoadsFromModelDirectory)
        {
            if (!Path.Exists(profile.ModelPath))
                throw new FileNotFoundException($"The selected model build is missing: {profile.ModelPath}");
            Add("--model-dir", profile.ModelPath);
            if (profile.UseDraft && !string.IsNullOrWhiteSpace(profile.DraftPath))
            {
                if (!Directory.Exists(profile.DraftPath))
                    throw new DirectoryNotFoundException($"The selected draft is missing: {profile.DraftPath}");
                Add("--draft-model", profile.DraftPath);
            }
        }
        Add(profile.TuningArguments);
        if (profile.ContextSize > 0) Add("--max-context", profile.ContextSize.ToString(CultureInfo.InvariantCulture));
        if (profile.PersistentCache) Add("--persistent-cache");
        info.Environment["HF_HUB_OFFLINE"] = "1";
        if (profile.Engine == "Decode") info.Environment["SPLASH_Q6_COPY_VERIFY"] = "1";
        if (OperatingSystem.IsMacOS())
            info.Environment["SPLASH_APP_PID"] = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        return info;
    }
}

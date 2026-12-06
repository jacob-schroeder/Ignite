#:project ../../src/Ignite.ModelHosting/Ignite.ModelHosting.csproj
#:property PublishAot=false

using System.Runtime.InteropServices;
using Ignite.ModelHosting.Harnesses;
using Ignite.ModelHosting.Splash;
using Ignite.Models.Profiles;

const string q6 = "unsloth/Qwen4-35B-A3B-GGUF:UD-Q6_K";
var temp = Directory.CreateTempSubdirectory("ignite-decode-launch-");
try
{
    CheckEngine("Decode", "IGNITE_DECODE_LAUNCHER", ".build/copy/candidate/build");
    CheckEngine("Combined", "IGNITE_COMBINED_LAUNCHER", ".build/host/build");
}
finally
{
    temp.Delete(recursive: true);
}

void CheckEngine(string engine, string overrideVariable, string buildPath)
{
    Environment.SetEnvironmentVariable(overrideVariable, null);
    var directory = temp.CreateSubdirectory(engine.ToLowerInvariant());
    var buildDir = directory.CreateSubdirectory(buildPath);
    var launcher = Path.Combine(directory.FullName, "serve.sh");
    var binary = Path.Combine(buildDir.FullName, "splash");
    using var backend = new SplashBackend(temp.FullName);
    Check(!Available());
    if (!OperatingSystem.IsMacOS() || RuntimeInformation.OSArchitecture != Architecture.Arm64) return;

    foreach (var path in new[] { launcher, binary })
    {
        File.WriteAllText(path, "#!/bin/sh\nexit 1\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserExecute);
    }
    File.WriteAllBytes(Path.Combine(buildDir.FullName, "splash.metallib"), []);
    Check(!Available());
    File.WriteAllBytes(Path.Combine(buildDir.FullName, "host-step.metallib"), []);
    if (engine == "Combined")
    {
        Check(!Available());
        File.WriteAllText(Path.Combine(buildDir.FullName, "half_cache.metal"), "");
    }
    Check(Available());

    var profile = Profile(engine, q6, "GGUF", true).WithCustomSettings("custom", "Edited", 8192, false, true);
    var command = backend.CreateStartInfo(profile);
    Check(command.FileName == launcher && !command.UseShellExecute);
    Check(command.ArgumentList.SequenceEqual([
        "--offline", "--host", HarnessEndpoint.Host, "--port", HarnessEndpoint.Port.ToString(),
        "--served-model-name", HarnessEndpoint.Alias, "--announce-served-name", "--model", q6,
        "--max-context", "8192", "--persistent-cache"
    ]));
    if (engine == "Decode") Check(command.Environment["SPLASH_Q6_COPY_VERIFY"] == "1");
    Check(command.Environment["SPLASH_APP_PID"] == Environment.ProcessId.ToString());
    foreach (var incompatible in new[] { Profile(engine, "fixture/other", "GGUF", true), Profile(engine, q6, "MLX", true), Profile(engine, q6, "GGUF", false) })
    {
        try { backend.CreateStartInfo(incompatible); }
        catch (NotSupportedException) { continue; }
        throw new InvalidOperationException("Accepted an incompatible decode profile.");
    }

    File.Delete(binary);
    Check(!Available());
    Environment.SetEnvironmentVariable(overrideVariable, launcher);
    Check(Available() && backend.CreateStartInfo(profile).FileName == launcher);
    Console.WriteLine($"Passed Q6 {engine} launch checks.");

    bool Available() => engine == "Decode" ? backend.DecodeAvailable : backend.CombinedAvailable;
}

static LaunchProfile Profile(string engine, string model, string format, bool prepared)
{
    var build = new ModelBuild("test", "fixture", "fixture", model, "", format, "", prepared);
    var preset = new LaunchPreset(engine.ToLowerInvariant(), engine, engine, false, false, [], 0);
    return LaunchProfile.FromPreset(build, preset, preset.Name, "");
}

static void Check(bool condition, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string? expression = null)
{
    if (!condition) throw new InvalidOperationException(expression);
}

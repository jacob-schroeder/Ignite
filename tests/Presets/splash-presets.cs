#:project ../../src/Ignite.ModelLibrary/Ignite.ModelLibrary.csproj
#:property PublishAot=false

using System.Runtime.InteropServices;
using System.Text.Json;
using Ignite.ModelLibrary;
using Ignite.Models.Profiles;

var temp = Directory.CreateTempSubdirectory("ignite-presets-");
try
{
    var data = temp.CreateSubdirectory("data").FullName;
    var splash = temp.CreateSubdirectory("splash").FullName;
    var launcher = Path.Combine(temp.FullName, "prefill");
    File.WriteAllText(launcher, "");
    Environment.SetEnvironmentVariable("IGNITE_PREFILL_LAUNCHER", launcher);
    Environment.SetEnvironmentVariable("IGNITE_DECODE_LAUNCHER", null);
    Environment.SetEnvironmentVariable("IGNITE_COMBINED_LAUNCHER", null);
    Environment.SetEnvironmentVariable("IGNITE_DATA_DIR", data);
    Environment.SetEnvironmentVariable("SPLASH_DATA_DIR", splash);
    Environment.SetEnvironmentVariable("HF_HUB_CACHE", Path.Combine(temp.FullName, "hub"));

    const string genericModel = "fixture/generic";
    const string fastModel = "mlx-community/Qwen4-35B-A3B-4bit-text";
    Manifest("GenericFixture", genericModel);
    Manifest("FastFixture", fastModel);
    Manifest("Q6Fixture", LaunchPreset.DecodeModelId, gguf: true);
    await using var controller = new ModelLibraryController(_ => { }, () => throw new InvalidOperationException("Unexpected model launch while reading presets."));
    await controller.InitializeAsync();
    var generic = Profiles("GenericFixture").Single();
    var fast = Profiles("FastFixture").Single();
    Check(generic.Name == generic.BuildName && generic.TuningArguments.Length == 0 && !generic.UseModelDirectory);
    Check(fast.UseModelDirectory && fast.TuningArguments.SequenceEqual(
        ["--language-only", "--verify-rows", "all", "--activations", "auto", "--ple-memory", "off"]));

    await controller.CreateAsync(generic, "Saved test configuration", 2048, false, true);
    var saved = Profiles("GenericFixture").Single(p => p.Name == "Saved test configuration");
    var file = Path.Combine(data, "splash-presets.json");
    var genericRecipe = new { modelId = genericModel, format = "MLX", key = "stock", name = "User preset", verifyRows = "all" };
    var fastRecipe = new { modelId = fastModel, format = "MLX", key = "stock", name = "Plain fast build" };
    var prefillRecipe = new { modelId = genericModel, format = "MLX", key = "prefill", name = "Prepared only" };
    File.WriteAllText(file, JsonSerializer.Serialize(new object[] { genericRecipe, fastRecipe, prefillRecipe }));
    await controller.RescanAsync();
    var changed = Profiles("GenericFixture");
    Check(changed.Length == 2 && changed.Single(p => p.Id == generic.Id).Name == genericRecipe.name);
    var custom = changed.Single(p => p.Id == saved.Id);
    Check(custom.SortOrder == int.MaxValue && custom.PersistentCache && custom.ContextSize == 2048);
    Check(custom.TuningArguments.SequenceEqual(["--verify-rows", "all"]));
    Check(Profiles("FastFixture").Single().TuningArguments.Length == 0);

    var models = Path.Combine(splash, "models");
    if (!OperatingSystem.IsWindows())
    {
        Directory.CreateDirectory(Path.Combine(models, "fixture"));
        Directory.CreateSymbolicLink(Path.Combine(models, genericModel), Path.Combine(models, ".resolved", "GenericFixture"));
        await controller.RescanAsync();
        Check(Profiles("GenericFixture").Single(p => p.Engine == "Prefill").Name == prefillRecipe.name);
        File.Delete(launcher);
        await controller.RescanAsync();
        Check(Profiles("GenericFixture").All(p => p.Engine != "Prefill"));
    }

    if (OperatingSystem.IsMacOS() && RuntimeInformation.OSArchitecture == Architecture.Arm64)
    {
        var decodeRoot = Directory.CreateDirectory(Path.Combine(data, "decode")).FullName;
        var decodeLauncher = Path.Combine(decodeRoot, "serve.sh");
        File.WriteAllText(decodeLauncher, "#!/bin/sh\nexit 1\n");
        File.SetUnixFileMode(decodeLauncher, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var decodeBuild = Directory.CreateDirectory(Path.Combine(decodeRoot, ".build", "copy", "candidate", "build")).FullName;
        var engine = Path.Combine(decodeBuild, "splash");
        File.WriteAllText(engine, "");
        File.SetUnixFileMode(engine, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        File.WriteAllText(Path.Combine(decodeBuild, "splash.metallib"), "");
        var hostMetal = Path.Combine(decodeBuild, "host-step.metallib");
        File.WriteAllText(hostMetal, "");
        await controller.RescanAsync();
        Check(Profiles("Q6Fixture").Single().Engine == "Splash"); // A registered alias is still required.

        Directory.CreateDirectory(Path.Combine(models, "unsloth"));
        Directory.CreateSymbolicLink(Path.Combine(models, LaunchPreset.DecodeModelId), Path.Combine(models, ".resolved", "Q6Fixture"));
        await controller.RescanAsync();
        var decode = Profiles("Q6Fixture").Single(p => p.Engine == "Decode");
        Check(decode.Name == "Experimental Q6 Decode" && decode.Id.EndsWith("/decode") && !decode.UseDraft && !decode.LoadsFromModelDirectory);
        Check(Profiles("FastFixture").All(p => p.Engine != "Decode"));
        await controller.CreateAsync(decode, "My Q6 edits", 2048, false, true);
        var savedDecode = Profiles("Q6Fixture").Single(p => p.Name == "My Q6 edits");
        Check(savedDecode.Engine == "Decode" && savedDecode.ContextSize == 2048 && savedDecode.PersistentCache);

        File.Delete(hostMetal);
        await controller.RescanAsync();
        Check(Profiles("Q6Fixture").Single().Engine == "Splash");
        File.WriteAllText(hostMetal, "");
        await controller.RescanAsync();
        Check(Profiles("Q6Fixture").Single(p => p.Id == savedDecode.Id).MatchesLaunch(savedDecode));
        Check(Profiles("Q6Fixture").All(p => p.Engine != "Combined"));

        var combinedRoot = Directory.CreateDirectory(Path.Combine(data, "combined")).FullName;
        var combinedBuild = Directory.CreateDirectory(Path.Combine(combinedRoot, ".build", "host", "build")).FullName;
        File.Copy(decodeLauncher, Path.Combine(combinedRoot, "serve.sh"));
        File.Copy(engine, Path.Combine(combinedBuild, "splash"));
        File.WriteAllText(Path.Combine(combinedBuild, "splash.metallib"), "");
        File.WriteAllText(Path.Combine(combinedBuild, "host-step.metallib"), "");
        File.WriteAllText(Path.Combine(combinedBuild, "half_cache.metal"), "");
        await controller.RescanAsync();
        var combined = Profiles("Q6Fixture").Single(p => p.Engine == "Combined");
        Check(combined.Name == "Experimental Q6 Combined" && combined.Id.EndsWith("/combined")
            && !combined.UseDraft && !combined.LoadsFromModelDirectory && combined.TuningArguments.Length == 0);
        Check(Profiles("FastFixture").All(p => p.Engine != "Combined"));
        Check(Profiles("Q6Fixture").Any(p => p.Engine == "Decode"));
    }

    File.WriteAllText(file, JsonSerializer.Serialize(new[] { genericRecipe, genericRecipe }));
    await controller.RescanAsync();
    Check(controller.Message.Contains("Duplicate stock preset"));
    Check(Profiles("GenericFixture").Single(p => p.Id == generic.Id).TuningArguments.Length == 0);
    Console.WriteLine("Passed generic, bundled and user preset checks, saved-profile identity, experimental engine eligibility, and invalid-file fallback.");

    LaunchProfile[] Profiles(string family) => controller.Models.Single(m => m.Family == family).Profiles.ToArray();

    void Manifest(string family, string model, bool gguf = false)
    {
        var dir = Directory.CreateDirectory(Path.Combine(splash, "models", ".resolved", family)).FullName;
        var name = gguf ? "weight.gguf" : "weight.safetensors";
        var weight = Path.Combine(dir, name);
        File.WriteAllBytes(weight, [1]);
        var files = new Dictionary<string, object> { ["target/" + name] = new { path = weight, bytes = 1 } };
        File.WriteAllText(Path.Combine(dir, "model.json"), JsonSerializer.Serialize(new
        {
            family, model, target_format = gguf ? "gguf" : "mlx-affine", files
        }));
    }
}
finally
{
    temp.Delete(recursive: true);
}

static void Check(bool condition, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string? expression = null)
{
    if (!condition) throw new InvalidOperationException(expression);
}

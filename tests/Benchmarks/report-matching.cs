#:project ../../src/Ignite.ModelLibrary/Ignite.ModelLibrary.csproj
#:property PublishAot=false

using System.Text.Json;
using System.Text.Json.Nodes;
using Ignite.ModelLibrary;
using Ignite.Models.Profiles;

var root = Directory.CreateTempSubdirectory("ignite-benchmarks-");
try
{
    void SetDirectory(string key, string folder) =>
        Environment.SetEnvironmentVariable(key, Path.Combine(root.FullName, folder));
    SetDirectory("IGNITE_DATA_DIR", "data");
    SetDirectory("SPLASH_DATA_DIR", "splash");
    SetDirectory("HF_HUB_CACHE", "hub");
    Environment.SetEnvironmentVariable("IGNITE_BENCHMARK_DIR", null);

    // A tiny complete registered manifest is enough to exercise the library without running inference.
    const string family = "Benchmark-fixture";
    var manifest = Directory.CreateDirectory(Path.Combine(root.FullName, "splash/models/.resolved/sample"));
    var weights = Path.Combine(manifest.FullName, "target.gguf");
    File.WriteAllBytes(weights, [1]);
    File.WriteAllText(Path.Combine(manifest.FullName, "model.json"), JsonSerializer.Serialize(new
    {
        family, model = "example/sample:Q6", target_format = "gguf",
        files = new Dictionary<string, object> { ["target/target.gguf"] = new { path = weights, bytes = 1 } }
    }));

    await using var library = new ModelLibraryController(_ => { }, () => throw new InvalidOperationException("Unexpected model launch during benchmark matching."));
    LaunchProfile Preset() => library.Models.Single(m => m.Family == family).Profiles.Single(p => p.Id.EndsWith("/stock"));
    LaunchProfile Custom() => library.Models.Single(m => m.Family == family).Profiles.Single(p => p.Name == "Extended context");
    await library.InitializeAsync();
    var preset = Preset();
    var reports = Directory.CreateDirectory(Path.Combine(root.FullName, "data/benchmarks"));
    JsonObject Record(LaunchProfile profile, string date, string hardware) => JsonSerializer.SerializeToNode(new
    {
        schema = "ignite.benchmark.v1", profileId = profile.Id, modelId = profile.ModelId, buildId = profile.BuildId, measuredOn = date,
        hardware, runtime = "Test runtime 7", workload = "Parsing", medianDecodeTokensPerSecond = 251.2,
        settings = new {
            engine = profile.Engine, prepared = profile.Prepared, useDraft = profile.UseDraft, draftPath = profile.DraftPath,
            useModelDirectory = profile.LoadsFromModelDirectory, persistentCache = profile.PersistentCache,
            contextSize = profile.ContextSize, tuningArguments = profile.TuningArguments
        }
    })!.AsObject();
    void Write(string file, JsonObject report) => File.WriteAllText(Path.Combine(reports.FullName, file), report.ToJsonString());
    void Check(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }

    Write("z-older.json", Record(preset, "2026-01-01", "Older device"));
    var preferred = Record(preset, "2026-01-02", "Fixture device");
    Write("arbitrary-filename.json", preferred);
    var mismatch = Record(preset, "2026-01-03", "Unrelated");
    mismatch["settings"]!["tuningArguments"] = JsonSerializer.SerializeToNode(new[] { "--different-mode" });
    Write("same-id-other-flags.json", mismatch);
    var otherBuild = Record(preset, "2026-01-04", "Unrelated");
    otherBuild["buildId"] = "different-build";
    Write("same-model-other-build.json", otherBuild);
    var invalid = Record(preset, "2026-01-05", "Unrelated");
    invalid["firstRunChecksPassed"] = 2;
    Write("missing-denominator.json", invalid);
    File.WriteAllText(Path.Combine(reports.FullName, "partial.json"), "{");

    await library.RescanAsync();
    var text = Preset().Benchmark;
    Check(text.Contains("Fixture device") && text.Contains("tok/s median") && !text.Contains("checks"), "Matched a different setup or fabricated a score.");
    await library.CreateAsync(Preset(), "Extended context", 4096, false, true);
    Check(Custom().Benchmark == "", "The custom configuration inherited a preset measurement.");
    var quality = Record(Custom(), "2026-01-06", "Second device");
    quality.Remove("medianDecodeTokensPerSecond");
    quality["firstRunChecksPassed"] = 5;
    quality["firstRunChecksTotal"] = 7;
    Write("custom-quality.json", quality);
    await library.RescanAsync();
    Check(Custom().Benchmark.Contains("5/7 checks") && !Custom().Benchmark.Contains("tok/s"), "A quality-only custom result must not imply throughput.");

    var overrideDirectory = Directory.CreateDirectory(Path.Combine(root.FullName, "overridden"));
    Environment.SetEnvironmentVariable("IGNITE_BENCHMARK_DIR", overrideDirectory.FullName);
    await library.RescanAsync();
    Check(Custom().Benchmark == "" && Preset().Benchmark == "", "The benchmark directory override was ignored.");
    Console.WriteLine("Passed benchmark matching, refresh, directory override, and quality-only reporting checks.");
}
finally
{
    root.Delete(recursive: true);
}

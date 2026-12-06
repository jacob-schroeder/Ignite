using System.Text.Json;
using Ignite.ModelLibrary.Benchmarks;
using Ignite.ModelLibrary.Presets;
using Ignite.ModelLibrary.Storage;
using Ignite.Models.Discovery;
using Ignite.Models.Profiles;

namespace Ignite.ModelLibrary;

internal sealed class ModelLibraryReader(ModelFolderStore folders, LaunchProfileStore savedProfiles)
{
    internal (LaunchProfile[] Profiles, string[] Roots, List<string> Warnings) Read(bool prefillAvailable, bool decodeAvailable, bool combinedAvailable)
    {
        var warnings = new List<string>();
        var reportDirectory = BenchmarkReportReader.DirectoryPath;
        var benchmarks = BenchmarkReportReader.Load(reportDirectory);
        string[] additionalRoots = [];
        try { additionalRoots = folders.ReadFolders(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException or ArgumentException)
        { warnings.Add($"Could not read saved folders: {ex.Message}"); }

        var presets = SplashPresetCatalog.Load(IgniteDataDirectory.DefaultPath, warnings);
        var saved = savedProfiles.ReadProfiles(warnings).ToLookup(p => (p.BuildId, p.Engine));
        var builds = ModelCatalog.Discover(additionalRoots);
        var names = builds.ToLookup(build => (build.Family, build.Name));
        var profiles = new List<LaunchProfile>();
        foreach (var build in builds)
        {
            foreach (var preset in presets.ForBuild(build, prefillAvailable, decodeAvailable, combinedAvailable))
            {
                var name = DisplayName(build, preset, names[(build.Family, build.Name)]);
                var template = LaunchProfile.FromPreset(build, preset, name, "");
                AddProfile(template);
                foreach (var item in saved[(build.Id, preset.Engine)])
                {
                    AddProfile(template.WithCustomSettings(item.Id, item.Name, item.ContextSize, item.UseDraft, item.PersistentCache));
                }
            }
        }
        var watched = ModelCatalog.Roots(additionalRoots).Append(savedProfiles.ProfilesDirectory).Append(reportDirectory).Distinct().ToArray();
        return (profiles.ToArray(), watched, warnings);

        void AddProfile(LaunchProfile profile)
        {
            var report = benchmarks[profile.Id].FirstOrDefault(item => item.Matches(profile));
            profiles.Add(report == null ? profile : profile.WithBenchmark(report.Summary()));
        }
    }

    private static string DisplayName(ModelBuild build, LaunchPreset preset, IEnumerable<ModelBuild> peers)
    {
        if (!peers.Skip(1).Any()) return preset.Name;
        var source = peers.Count(other => other.ModelId == build.ModelId) > 1
            ? $"{build.ModelId} · {build.Id[..Math.Min(8, build.Id.Length)]}" : build.ModelId;
        return $"{preset.Name} ({source})";
    }
}

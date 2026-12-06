using System.Text.Json;

namespace Ignite.ModelLibrary.Storage;

public sealed class LaunchProfileStore(string directory)
{
    public string ProfilesDirectory { get; } = Path.Combine(directory, "profiles");

    public IReadOnlyList<SavedLaunchProfile> ReadProfiles(List<string> warnings)
    {
        var result = new List<SavedLaunchProfile>();
        var profiles = ProfilesDirectory;
        if (!Directory.Exists(profiles)) return result;
        foreach (var file in Directory.EnumerateFiles(profiles, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                var value = JsonSettingsFile.Read<SavedLaunchProfile>(file);
                if (!Guid.TryParseExact(value.Id, "N", out _) || Path.GetFileNameWithoutExtension(file) != value.Id
                    || string.IsNullOrWhiteSpace(value.Name) || string.IsNullOrWhiteSpace(value.BuildId)
                    || string.IsNullOrWhiteSpace(value.Engine) || value.ContextSize < 0)
                    throw new InvalidDataException("Invalid configuration fields.");
                result.Add(value);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidDataException)
            {
                warnings.Add($"Could not read {Path.GetFileName(file)}: {ex.Message}");
            }
        }
        return result;
    }

    public void Save(SavedLaunchProfile profile) =>
        JsonSettingsFile.Write(Path.Combine(ProfilesDirectory, profile.Id + ".json"), profile, replace: false);
}

using System.Text.Json;
using System.Text.Json.Serialization;
using Ignite.Models.Profiles;

namespace Ignite.ModelLibrary.Presets;

internal sealed class SplashPresetCatalog
{
    private const string FileName = "splash-presets.json";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };

    private readonly Dictionary<(string ModelId, string Key), SplashPresetRecipe> recipes;

    private SplashPresetCatalog(Dictionary<(string, string), SplashPresetRecipe> recipes) => this.recipes = recipes;

    internal static SplashPresetCatalog Load(string dataDirectory, List<string> warnings)
    {
        using var bundled = typeof(SplashPresetCatalog).Assembly.GetManifestResourceStream(
            "Ignite.ModelLibrary.Presets." + FileName) ?? throw new InvalidDataException("Bundled Splash presets are missing.");
        var recipes = Read(bundled);
        try
        {
            using var file = File.OpenRead(Path.Combine(dataDirectory, FileName));
            foreach (var (key, recipe) in Read(file)) recipes[key] = recipe;
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            warnings.Add($"Could not load {FileName}. Using the bundled presets. {ex.Message}");
        }
        return new SplashPresetCatalog(recipes);
    }

    internal IEnumerable<LaunchPreset> ForBuild(ModelBuild build, bool prefillAvailable, bool decodeAvailable, bool combinedAvailable)
    {
        bool localDraft = !build.Prepared && !string.IsNullOrWhiteSpace(build.DraftPath);
        if (recipes.TryGetValue((build.ModelId, "stock"), out var stock) && stock.Format == build.Format)
            yield return stock.CreatePreset(localDraft);
        else
            yield return new LaunchPreset("stock", build.Name, "Splash", localDraft, false, [], SplashPresetRecipe.DefaultSortOrder);

        if (build.Prepared && prefillAvailable && recipes.TryGetValue((build.ModelId, "prefill"), out var prefill)
            && prefill.Format == build.Format)
            yield return prefill.CreatePreset(false);

        if (build.Prepared && decodeAvailable && recipes.TryGetValue((build.ModelId, "decode"), out var decode)
            && decode.Format == build.Format)
            yield return decode.CreatePreset(false);

        if (build.Prepared && combinedAvailable && recipes.TryGetValue((build.ModelId, "combined"), out var combined)
            && combined.Format == build.Format)
            yield return combined.CreatePreset(false);
    }

    private static Dictionary<(string, string), SplashPresetRecipe> Read(Stream stream)
    {
        var entries = JsonSerializer.Deserialize<SplashPresetRecipe?[]>(stream, JsonOptions)
            ?? throw new InvalidDataException("Expected an array of presets.");
        var recipes = new Dictionary<(string, string), SplashPresetRecipe>();
        foreach (var entry in entries)
        {
            if (entry == null) throw new InvalidDataException("A preset cannot be null.");
            entry.Validate();
            if (!recipes.TryAdd((entry.ModelId, entry.Key), entry))
                throw new InvalidDataException($"Duplicate {entry.Key} preset for {entry.ModelId}.");
        }
        return recipes;
    }
}

using Ignite.Models.Profiles;

namespace Ignite.ModelLibrary.Presets;

internal sealed class SplashPresetRecipe
{
    internal const int DefaultSortOrder = 100;

    public required string ModelId { get; init; }
    public required string Format { get; init; }
    public required string Key { get; init; }
    public required string Name { get; init; }
    public int SortOrder { get; init; } = DefaultSortOrder;
    public bool UseModelDirectory { get; init; }
    public bool LanguageOnly { get; init; }
    public string? VerifyRows { get; init; }
    public string? Activations { get; init; }
    public string? PleMemory { get; init; }

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(ModelId) || string.IsNullOrWhiteSpace(Name))
            throw new InvalidDataException("Each preset needs a modelId and a name.");
        if (Key is not ("stock" or "prefill" or "decode" or "combined") || Format is not ("MLX" or "GGUF"))
            throw new InvalidDataException($"Unrecognized preset key or weight format for {ModelId}.");
        if ((Key is "decode" or "combined") && (ModelId != LaunchPreset.DecodeModelId || Format != "GGUF"))
            throw new InvalidDataException($"The {Key} preset requires the GGUF build {LaunchPreset.DecodeModelId}.");
        if (SortOrder < 0 || SortOrder == int.MaxValue)
            throw new InvalidDataException($"sortOrder must be between 0 and {int.MaxValue - 1} for {ModelId}.");
        if (VerifyRows is not (null or "auto" or "all") || Activations is not (null or "auto" or "bf16")
            || PleMemory is not (null or "auto" or "off"))
            throw new InvalidDataException($"Unsupported Splash tuning settings for {ModelId}.");
    }

    internal LaunchPreset CreatePreset(bool useDraft)
    {
        var args = new List<string>();
        if (LanguageOnly) args.Add("--language-only");
        if (VerifyRows != null) args.AddRange(["--verify-rows", VerifyRows]);
        if (Activations != null) args.AddRange(["--activations", Activations]);
        if (PleMemory != null) args.AddRange(["--ple-memory", PleMemory]);
        var engine = Key switch { "stock" => "Splash", "prefill" => "Prefill", "decode" => "Decode", "combined" => "Combined",
            _ => throw new InvalidDataException($"Unrecognized preset key '{Key}'.") };
        return new LaunchPreset(Key, Name, engine, useDraft,
            UseModelDirectory, args.ToArray(), SortOrder);
    }
}

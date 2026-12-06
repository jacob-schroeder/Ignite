using Ignite.Models.Profiles;

namespace Ignite.ModelLibrary.Benchmarks;

internal sealed class BenchmarkLaunchSettings
{
    public required string Engine { get; init; }
    public required bool Prepared { get; init; }
    public required bool UseDraft { get; init; }
    public required string DraftPath { get; init; }
    public required bool UseModelDirectory { get; init; }
    public required int ContextSize { get; init; }
    public required bool PersistentCache { get; init; }
    public required string[] TuningArguments { get; init; }

    internal bool Matches(LaunchProfile profile) =>
        Engine == profile.Engine && Prepared == profile.Prepared && UseDraft == profile.UseDraft &&
        DraftPath == profile.DraftPath && UseModelDirectory == profile.LoadsFromModelDirectory &&
        ContextSize == profile.ContextSize && PersistentCache == profile.PersistentCache &&
        TuningArguments != null && TuningArguments.SequenceEqual(profile.TuningArguments, StringComparer.Ordinal);
}

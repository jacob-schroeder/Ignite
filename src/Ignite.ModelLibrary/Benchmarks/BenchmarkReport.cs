using Ignite.Models.Profiles;

namespace Ignite.ModelLibrary.Benchmarks;

internal sealed class BenchmarkReport
{
    public required string Schema { get; init; }
    public required string ProfileId { get; init; }
    public required string BuildId { get; init; }
    public required string ModelId { get; init; }
    public required BenchmarkLaunchSettings Settings { get; init; }
    public required DateOnly MeasuredOn { get; init; }
    public required string Hardware { get; init; }
    public required string Runtime { get; init; }
    public required string Workload { get; init; }
    public double? MedianDecodeTokensPerSecond { get; init; }
    public int? FirstRunChecksPassed { get; init; }
    public int? FirstRunChecksTotal { get; init; }

    internal bool IsValid()
    {
        if (Schema != "ignite.benchmark.v1" || string.IsNullOrWhiteSpace(ProfileId) ||
            string.IsNullOrWhiteSpace(BuildId) || string.IsNullOrWhiteSpace(ModelId) || Settings == null || MeasuredOn == default ||
            string.IsNullOrWhiteSpace(Hardware) || string.IsNullOrWhiteSpace(Runtime) || string.IsNullOrWhiteSpace(Workload))
            return false;

        if (MedianDecodeTokensPerSecond is double speed && (!double.IsFinite(speed) || speed <= 0))
            return false;
        if (FirstRunChecksPassed.HasValue || FirstRunChecksTotal.HasValue)
            return FirstRunChecksTotal > 0 && FirstRunChecksPassed >= 0 && FirstRunChecksPassed <= FirstRunChecksTotal;
        return MedianDecodeTokensPerSecond.HasValue;
    }

    internal bool Matches(LaunchProfile profile) =>
        ModelId == profile.ModelId && BuildId == profile.BuildId && Settings.Matches(profile);

    internal string Summary()
    {
        var parts = new List<string> { Hardware, Runtime, Workload };
        if (MedianDecodeTokensPerSecond is double speed) parts.Add($"{speed:F1} tok/s median");
        if (FirstRunChecksPassed is int passed) parts.Add($"{passed}/{FirstRunChecksTotal} checks on first run");
        return string.Join(" · ", parts);
    }
}

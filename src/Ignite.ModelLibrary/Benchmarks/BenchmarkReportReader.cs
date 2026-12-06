using System.Text.Json;
using Ignite.ModelLibrary.Storage;

namespace Ignite.ModelLibrary.Benchmarks;

internal static class BenchmarkReportReader
{
    internal static string DirectoryPath
    {
        get
        {
            var configured = Environment.GetEnvironmentVariable("IGNITE_BENCHMARK_DIR");
            return string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(IgniteDataDirectory.DefaultPath, "benchmarks")
                : Path.GetFullPath(configured);
        }
    }

    internal static ILookup<string, BenchmarkReport> Load(string directory)
    {
        var reports = new List<BenchmarkReport>();
        try
        {
            foreach (var path in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal))
            {
                try
                {
                    var report = JsonSettingsFile.Read<BenchmarkReport>(path);
                    if (report.IsValid()) reports.Add(report);
                }
                catch (Exception ex) when (ex is JsonException or IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    // Ignore unrelated reports and incomplete writes in a shared benchmark directory.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Benchmarks are optional, including when their directory is on a disconnected drive.
        }
        return reports.OrderByDescending(report => report.MeasuredOn).ToLookup(report => report.ProfileId, StringComparer.Ordinal);
    }
}

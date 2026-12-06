using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ignite.Models.Profiles;

namespace Ignite.ModelHosting.Background;

internal static class ModelHostProtocol
{
    internal sealed record Request(string Command, LaunchProfile? Profile);
    internal sealed record Response(ModelServerStatus? Status, string? Error);

    internal static string PipeName(string dataDirectory)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));
        if (OperatingSystem.IsWindows()) path = path.ToUpperInvariant();
        var identity = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\n" + path;
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        return "ignite-host-v1-" + Convert.ToHexStringLower(digest.AsSpan(0, 12));
    }

    internal static async Task<ModelServerStatus> SendAsync(NamedPipeClientStream connectedPipe, string command,
        LaunchProfile? profile, CancellationToken token)
    {
        await WriteAsync(connectedPipe, new Request(command, profile), token).ConfigureAwait(false);
        var response = await ReadAsync<Response>(connectedPipe, token).ConfigureAwait(false);
        if (response.Error is not null) throw new InvalidOperationException(response.Error);
        var status = response.Status;
        var valid = status?.State switch
        {
            "Stopped" => status.Profile is null,
            "Starting" or "Ready" or "Stopping" or "Error" => IsValidProfile(status.Profile),
            _ => false
        };
        return valid ? status! : throw new InvalidDataException("Invalid status from the model host.");
    }

    private const int MaximumMessageBytes = 1024 * 1024;

    internal static bool IsValidProfile(LaunchProfile? profile) =>
        profile is not null && !string.IsNullOrWhiteSpace(profile.Id) && !string.IsNullOrWhiteSpace(profile.Name) &&
        !string.IsNullOrWhiteSpace(profile.BuildId) && !string.IsNullOrWhiteSpace(profile.BuildName) &&
        !string.IsNullOrWhiteSpace(profile.Family) && !string.IsNullOrWhiteSpace(profile.ModelId) &&
        !string.IsNullOrWhiteSpace(profile.Format) && profile.ModelPath is not null &&
        (!profile.LoadsFromModelDirectory || !string.IsNullOrWhiteSpace(profile.ModelPath)) &&
        !string.IsNullOrWhiteSpace(profile.Engine) && profile.DraftPath is not null &&
        profile.TuningArguments is not null && profile.TuningArguments.All(arg => !string.IsNullOrWhiteSpace(arg)) &&
        profile.ContextSize >= 0;

    internal static async Task<T> ReadAsync<T>(Stream stream, CancellationToken token) where T : class
    {
        byte[] header = new byte[sizeof(int)];
        await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is <= 0 or > MaximumMessageBytes) throw new InvalidDataException("Invalid model host message length.");
        byte[] payload = new byte[length];
        await stream.ReadExactlyAsync(payload, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(payload) ?? throw new InvalidDataException("Empty model host message.");
    }

    internal static async Task WriteAsync<T>(Stream stream, T value, CancellationToken token)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(value);
        if (payload.Length > MaximumMessageBytes) throw new InvalidDataException("Model host message is too large.");
        byte[] header = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, token).ConfigureAwait(false);
        await stream.WriteAsync(payload, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }
}

using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Ignite.ModelHosting.Harnesses;
using Ignite.Models.Profiles;

namespace Ignite.ModelHosting.Splash;

public sealed class SplashBackend(string dataDirectory) : IModelServerBackend
{
    private readonly SplashInstallation installation = new(dataDirectory);
    public string Name => "Splash";
    public bool PrefillAvailable => installation.PrefillAvailable;
    public bool DecodeAvailable => installation.DecodeAvailable;
    public bool CombinedAvailable => installation.CombinedAvailable;

    public ProcessStartInfo CreateStartInfo(LaunchProfile profile) => SplashLaunchCommand.Create(profile, installation);

    private readonly HttpClient client = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        BaseAddress = new Uri($"http://{HarnessEndpoint.Host}:{HarnessEndpoint.Port}/"),
        Timeout = TimeSpan.FromSeconds(3)
    };

    public async Task<bool> IsReadyAsync(string modelId, int pid, CancellationToken token)
    {
        try
        {
            using var status = await GetJsonAsync("status", token).ConfigureAwait(false);
            if (status is null) return false;
            var root = status.RootElement;
            var instance = root.GetProperty("instance");
            if (instance.GetProperty("pid").GetInt32() != pid ||
                !String.Equals(instance.GetProperty("model").GetString(), modelId, StringComparison.Ordinal))
                throw new InvalidOperationException($"The service on port {HarnessEndpoint.Port} does not match the Splash instance Ignite started.");
            if (!root.GetProperty("ready").GetBoolean()) return false;

            using var models = await GetServedModelsAsync(token).ConfigureAwait(false);
            return models is not null && models.RootElement.GetProperty("data").EnumerateArray()
                .Any(item => item.GetProperty("id").GetString() == HarnessEndpoint.Alias);
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
    }

    public Task<JsonDocument?> GetServedModelsAsync(CancellationToken token) => GetJsonAsync("v1/models", token);

    private async Task<JsonDocument?> GetJsonAsync(string route, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, route);
        if (Environment.GetEnvironmentVariable("SPLASH_API_KEY") is { Length: > 0 } key)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var response = await client.SendAsync(request, token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.ServiceUnavailable) return null;
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Splash returned HTTP {(int)response.StatusCode} from /{route}.");
        await using var body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        return await JsonDocument.ParseAsync(body, cancellationToken: token).ConfigureAwait(false);
    }

    public void Dispose() => client.Dispose();
}

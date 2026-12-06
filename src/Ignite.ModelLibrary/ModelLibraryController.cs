using System.Diagnostics;
using Ignite.ModelHosting.Background;
using Ignite.ModelHosting.Harnesses;
using Ignite.ModelHosting.Splash;
using Ignite.ModelLibrary.Monitoring;
using Ignite.ModelLibrary.Storage;
using Ignite.Models.Profiles;

namespace Ignite.ModelLibrary;

public sealed class ModelLibraryController : IAsyncDisposable
{
    private readonly ModelFolderStore folders;
    private readonly LaunchProfileStore savedProfiles;
    private readonly ModelLibraryReader reader;
    private readonly LibraryFolderMonitor monitor;
    private readonly Action<Action> post;
    private readonly SplashBackend backend;
    private readonly ModelHostClient server;
    private readonly Dictionary<string, string> selection = new(StringComparer.OrdinalIgnoreCase);
    private LaunchProfile[] profiles = [];
    private Task? scan;
    private bool rescanRequested, disposed;

    public string BaseUrl => HarnessEndpoint.BaseUrl;
    public string Alias => HarnessEndpoint.Alias;
    public string Message { get; private set; } = "";
    public bool IsScanning { get; private set; }
    public IReadOnlyList<LibraryModelEntry> Models { get; private set; } = [];
    public event Action? Changed;

    /// <param name="postToUi">Posts folder and server notifications to the same synchronization context used to call the controller.</param>
    /// <param name="createHostStartInfo">Creates the background host command when a model is first started.</param>
    public ModelLibraryController(Action<Action> postToUi, Func<ProcessStartInfo> createHostStartInfo)
    {
        post = postToUi;
        var dataDirectory = IgniteDataDirectory.DefaultPath;
        backend = new SplashBackend(dataDirectory);
        server = new ModelHostClient(dataDirectory, createHostStartInfo);
        folders = new ModelFolderStore(dataDirectory);
        savedProfiles = new LaunchProfileStore(dataDirectory);
        reader = new ModelLibraryReader(folders, savedProfiles);
        monitor = new LibraryFolderMonitor(postToUi, () => _ = RescanAsync());
        server.Changed += ServerChanged;
    }

    public Task InitializeAsync() => Task.WhenAll(RescanAsync(), server.InitializeAsync());

    public Task RescanAsync()
    {
        if (disposed) return Task.CompletedTask;
        rescanRequested = true;
        if (scan == null || scan.IsCompleted) scan = ScanLoopAsync();
        return scan;
    }

    private async Task ScanLoopAsync()
    {
        IsScanning = true;
        Changed?.Invoke();
        try
        {
            while (rescanRequested && !disposed)
            {
                rescanRequested = false;
                var catalog = await Task.Run(() => reader.Read(backend.PrefillAvailable, backend.DecodeAvailable, backend.CombinedAvailable));
                if (disposed) return;
                profiles = catalog.Profiles;
                monitor.UpdateRoots(catalog.Roots, catalog.Warnings);
                Message = string.Join(Environment.NewLine, catalog.Warnings);
                PublishModels();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException
            or InvalidDataException or ArgumentException)
        {
            Message = $"Could not refresh the library. {ex.Message}";
        }
        finally
        {
            IsScanning = false;
            if (!disposed) Changed?.Invoke();
        }
    }

    public async Task AddFolderAsync(string path)
    {
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException(path);
        folders.AddFolder(path);
        await RescanAsync();
    }

    public async Task CreateAsync(LaunchProfile template, string name, int contextSize, bool useDraft, bool persistentCache)
    {
        if (!profiles.Any(p => p.Id == template.Id)) throw new InvalidOperationException("This build is no longer installed. Rescan the library.");
        if (useDraft && template.Prepared && template.Format == "GGUF")
            throw new ArgumentException("This registered GGUF build uses its configured draft automatically.");
        var names = profiles.Where(p => p.Family == template.Family).Select(p => p.Name).ToArray();
        var error = LaunchProfileRules.Validate(name, names, contextSize, useDraft, template.DraftPath);
        if (error.Length != 0) throw new ArgumentException(error);
        var id = Guid.NewGuid().ToString("N");
        savedProfiles.Save(new SavedLaunchProfile(id, name.Trim(), template.BuildId, template.Engine, useDraft, persistentCache, contextSize));
        selection[template.Family] = id;
        await RescanAsync();
    }

    public void Select(string family, string profileId)
    {
        if (selection.GetValueOrDefault(family) == profileId || !profiles.Any(p => p.Family == family && p.Id == profileId)) return;
        selection[family] = profileId;
        PublishModels();
    }

    public async Task StartAsync(LaunchProfile profile)
    {
        if (disposed) return;
        var current = profiles.FirstOrDefault(p => p.Id == profile.Id);
        if (current == null) throw new InvalidOperationException("This configuration is unavailable. Rescan the library.");
        await server.StartAsync(current);
    }

    public Task StopAsync() => server.StopAsync();

    public async Task<string> GetDeepSeekSetupAsync(CancellationToken token)
    {
        var running = server.Status;
        if (running.State != "Ready")
            throw new InvalidOperationException("Start a model and wait for Ready for Harness before copying its provider.");

        try
        {
            using var models = await backend.GetServedModelsAsync(token).ConfigureAwait(false);
            if (models == null || !ReferenceEquals(running, server.Status))
                throw new InvalidOperationException("The active server changed. Wait for Ready for Harness and try again.");
            return HarnessSetup.DeepSeek(models.RootElement);
        }
        catch (OperationCanceledException ex) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("The active server timed out while reporting its context window.", ex);
        }
    }

    private void ServerChanged() => post(() => { if (!disposed) PublishModels(); });

    private void PublishModels()
    {
        var serverStatus = server.Status;
        var running = serverStatus.Profile;
        var state = serverStatus.State;
        // Keep an owned process reachable even if its removable disk is disconnected.
        var all = running != null && profiles.All(p => p.Id != running.Id)
            ? profiles.Append(running) : profiles.AsEnumerable();
        Models = all.GroupBy(p => p.Family, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key)
            .Select(group =>
            {
                var options = group.OrderBy(p => p.SortOrder).ThenBy(p => p.Name).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
                var owned = running != null && options.Any(p => p.Id == running.Id);
                var selectedId = selection.GetValueOrDefault(group.Key) ?? (owned ? running!.Id : null);
                var selected = options.FirstOrDefault(p => p.Id == selectedId) ?? options[0];
                var status = owned ? state switch { "Ready" => "Ready for Harness", "Starting" => "Starting…",
                    "Stopping" => "Stopping…", "Error" => "Error", _ => "Stopped" } : "Stopped";
                return new LibraryModelEntry(group.Key, options, selected, status, owned && state is ("Ready" or "Starting" or "Stopping"),
                    owned ? running : null, owned ? serverStatus.Error : null);
            }).ToArray();
        Changed?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        monitor.Dispose();
        server.Changed -= ServerChanged;
        try { await server.DisposeAsync(); }
        finally { backend.Dispose(); }
    }
}

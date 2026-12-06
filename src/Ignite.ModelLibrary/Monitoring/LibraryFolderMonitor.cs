namespace Ignite.ModelLibrary.Monitoring;

/// <summary>Coalesces filesystem changes and notices when removable libraries appear or disappear.</summary>
internal sealed class LibraryFolderMonitor : IDisposable
{
    private readonly Action<Action> post;
    private readonly Dictionary<string, FileSystemWatcher> watchers = new();
    private readonly Timer debounce;
    private readonly Timer checkMounts;
    private string[] roots = [];
    private bool disposed;

    internal LibraryFolderMonitor(Action<Action> post, Action refresh)
    {
        this.post = post;
        debounce = new Timer(_ => post(() => { if (!disposed) refresh(); }));
        checkMounts = new Timer(_ => post(CheckMounts));
    }

    internal void UpdateRoots(string[] folders, List<string> warnings)
    {
        roots = folders;
        var present = roots.Where(Directory.Exists).ToHashSet();
        foreach (var path in watchers.Keys.Except(present).ToArray())
        {
            watchers[path].Dispose();
            watchers.Remove(path);
        }
        foreach (var path in present.Where(path => !watchers.ContainsKey(path)))
        {
            FileSystemWatcher? watcher = null;
            try
            {
                watcher = new FileSystemWatcher(path)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
                };
                watcher.Created += FileChanged;
                watcher.Changed += FileChanged;
                watcher.Deleted += FileChanged;
                watcher.Renamed += FileChanged;
                watcher.Error += (_, _) => post(() => RecoverWatcher(path, watcher));
                watcher.EnableRaisingEvents = true;
                watchers.Add(path, watcher);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                watcher?.Dispose();
                warnings.Add($"Automatic updates for {path} are unavailable. Use Rescan. {ex.Message}");
            }
        }
        checkMounts.Change(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15));
    }

    private void RecoverWatcher(string path, FileSystemWatcher watcher)
    {
        if (disposed || watchers.GetValueOrDefault(path) != watcher) return;
        watchers.Remove(path);
        watcher.Dispose();
        ScheduleRefresh();
    }

    private void CheckMounts()
    {
        if (!disposed && roots.Any(path => Directory.Exists(path) != watchers.ContainsKey(path))) ScheduleRefresh();
    }

    private void FileChanged(object sender, FileSystemEventArgs args) => post(ScheduleRefresh);

    private void ScheduleRefresh()
    {
        if (!disposed) debounce.Change(750, Timeout.Infinite);
    }

    public void Dispose()
    {
        disposed = true;
        debounce.Dispose();
        checkMounts.Dispose();
        foreach (var watcher in watchers.Values) watcher.Dispose();
        watchers.Clear();
    }
}

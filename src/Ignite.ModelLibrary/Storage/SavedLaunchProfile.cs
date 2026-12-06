namespace Ignite.ModelLibrary.Storage;

public sealed record SavedLaunchProfile(string Id, string Name, string BuildId, string Engine,
    bool UseDraft, bool PersistentCache, int ContextSize);

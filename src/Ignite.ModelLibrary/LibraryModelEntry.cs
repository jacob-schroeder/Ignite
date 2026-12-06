using Ignite.Models.Profiles;

namespace Ignite.ModelLibrary;

public sealed record LibraryModelEntry(string Family, IReadOnlyList<LaunchProfile> Profiles, LaunchProfile Selected,
    string Status, bool IsActive, LaunchProfile? ActiveProfile, string? Error);

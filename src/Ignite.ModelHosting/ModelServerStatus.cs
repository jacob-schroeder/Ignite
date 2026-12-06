using Ignite.Models.Profiles;

namespace Ignite.ModelHosting;

public sealed record ModelServerStatus(string State, LaunchProfile? Profile, string? Error);

using System.Diagnostics;
using Ignite.Models.Profiles;

namespace Ignite.ModelHosting;

public interface IModelServerBackend : IDisposable
{
    string Name { get; }
    ProcessStartInfo CreateStartInfo(LaunchProfile profile);
    Task<bool> IsReadyAsync(string modelId, int pid, CancellationToken token);
}

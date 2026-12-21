using LaunchPilot.Core.Models.Runtime;

namespace LaunchPilot.Core.Interfaces;

public interface IDisplayService
{
    /// <summary>
    /// Returns a snapshot of the currently connected displays.
    /// </summary>
    Task<IReadOnlyList<DisplayInfo>> GetConnectedDisplaysAsync(
        CancellationToken cancellationToken = default);
}

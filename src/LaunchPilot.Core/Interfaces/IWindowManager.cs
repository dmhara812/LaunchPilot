using LaunchPilot.Core.Models.Runtime;

namespace LaunchPilot.Core.Interfaces;

public interface IWindowManager
{
    /// <summary>
    /// Locates the target process window and attempts
    /// to apply the requested display and window placement.
    /// </summary>
    Task<WindowPlacementResult> ApplyPlacementAsync(
        WindowPlacementRequest request,
        CancellationToken cancellationToken = default);
}
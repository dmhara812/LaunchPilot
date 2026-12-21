using LaunchPilot.Core.Models.Runtime;

namespace LaunchPilot.Core.Interfaces;

public interface IProcessLauncher
{
    /// <summary>
    /// Starts an executable using its supplied arguments
    /// and optional working directory.
    /// </summary>
    Task<ProcessLaunchResult> StartAsync(
        ProcessLaunchRequest request,
        CancellationToken cancellationToken = default);
}
using LaunchPilot.Core.Models;
using LaunchPilot.Core.Models.Runtime;

namespace LaunchPilot.Core.Interfaces;

public interface IWorkspaceProfileExecutor
{
    Task<WorkspaceExecutionResult> ExecuteAsync(
        WorkspaceProfile profile,
        CancellationToken cancellationToken = default);
}

using LaunchPilot.Core.Models;
using LaunchPilot.Core.Models.Persistence;

namespace LaunchPilot.Core.Interfaces;

public interface IWorkspaceProfileStore
{
    Task<WorkspaceProfileCatalog> ListAsync(
        CancellationToken cancellationToken = default);

    Task<WorkspaceProfile?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task CreateAsync(
        WorkspaceProfile profile,
        CancellationToken cancellationToken = default);

    Task UpdateAsync(
        WorkspaceProfile profile,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
using LaunchPilot.Core.Models;

namespace LaunchPilot.Core.Interfaces;

public interface IWorkspaceProfileFileService
{
    // Parsing and validation only. Importing does not save or execute.
    Task<WorkspaceProfile> ImportAsync(
        string filePath,
        CancellationToken cancellationToken = default);

    Task ExportAsync(
        string filePath,
        WorkspaceProfile profile,
        bool overwrite = false,
        CancellationToken cancellationToken = default);
}

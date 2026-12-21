using LaunchPilot.Core.Models;

namespace LaunchPilot.Core.Models.Persistence;

public sealed record WorkspaceProfileFileIssue(
    string FileName,
    WorkspaceProfileFileError Error,
    string Message);

public sealed record WorkspaceProfileCatalog(
    IReadOnlyList<WorkspaceProfile> Profiles,
    IReadOnlyList<WorkspaceProfileFileIssue> Issues);
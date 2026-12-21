namespace LaunchPilot.Core.Models.Persistence;

public enum WorkspaceProfileFileError
{
    InvalidDocument,
    UnsupportedSchemaVersion,
    InvalidProfile,
    TooLarge,
    IdentityMismatch,
    AlreadyExists,
    NotFound,
    InvalidFileName,
    ReadFailed
}
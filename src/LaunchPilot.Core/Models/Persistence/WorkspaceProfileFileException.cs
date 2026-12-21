using LaunchPilot.Core.Models;
using LaunchPilot.Core.Validation;

namespace LaunchPilot.Core.Models.Persistence;

public sealed class WorkspaceProfileFileException : Exception
{
    public WorkspaceProfileFileError Error { get; }

    public IReadOnlyList<ProfileValidationError> ValidationErrors { get; }

    public WorkspaceProfileFileException(
        WorkspaceProfileFileError error,
        string message,
        IReadOnlyList<ProfileValidationError>? validationErrors = null)
        : base(message)
    {
        Error = error;
        ValidationErrors = validationErrors is null
            ? Array.Empty<ProfileValidationError>()
            : Array.AsReadOnly(validationErrors.ToArray());
    }
}
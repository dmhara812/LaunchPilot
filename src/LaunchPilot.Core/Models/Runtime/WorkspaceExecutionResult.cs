using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models;
using LaunchPilot.Core.Validation;

namespace LaunchPilot.Core.Models.Runtime;

public sealed record WorkspaceExecutionResult(
    Guid ProfileId,
    WorkspaceExecutionStatus Status,
    IReadOnlyList<ApplicationExecutionResult> Applications,
    IReadOnlyList<ProfileValidationError> ValidationErrors);
    
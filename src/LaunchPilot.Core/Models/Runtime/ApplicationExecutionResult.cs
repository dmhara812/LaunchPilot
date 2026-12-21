using LaunchPilot.Core.Enums;

namespace LaunchPilot.Core.Models.Runtime;

public sealed record ApplicationExecutionResult(
    Guid ApplicationId,
    string ApplicationName,
    ApplicationExecutionStatus Status,
    ProcessLaunchResult? Launch = null,
    WindowPlacementResult? Placement = null,
    string? RequestedDisplayId = null,
    string? EffectiveDisplayId = null,
    string? Message = null);
    
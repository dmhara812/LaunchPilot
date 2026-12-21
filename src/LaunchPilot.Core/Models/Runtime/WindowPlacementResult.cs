using LaunchPilot.Core.Enums;

namespace LaunchPilot.Core.Models.Runtime;

public sealed record WindowPlacementResult(
    WindowPlacementStatus Status,
    string? Message = null
)
{
    public bool IsApplied =>
        Status == WindowPlacementStatus.Applied;
}
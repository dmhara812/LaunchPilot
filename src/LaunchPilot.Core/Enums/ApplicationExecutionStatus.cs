namespace LaunchPilot.Core.Enums;

public enum ApplicationExecutionStatus
{
    Disabled = 0,
    NotAttempted = 1,
    LaunchFailed = 2,
    Launched = 3,
    LaunchedWithoutIdentity = 4,
    PlacementSkipped = 5,
    PlacementApplied = 6,
    PlacementFailed = 7,
    Cancelled = 8
}
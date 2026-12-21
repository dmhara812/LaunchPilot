using LaunchPilot.Core.Enums;

namespace LaunchPilot.Core.Models;

public sealed record WindowPlacement
{
    public required string TargetDisplayId { get; init; }

    public WindowLaunchMode Mode { get; init; }
        = WindowLaunchMode.Normal;

    public MissingDisplayBehavior OnMissingDisplay { get; init; }
        = MissingDisplayBehavior.SkipPlacement;

    public WindowBounds? Bounds { get; init; }
}
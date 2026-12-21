using LaunchPilot.Core.Enums;

namespace LaunchPilot.Core.Models.Runtime;

public sealed record WindowPlacementRequest
{
    public required ProcessIdentity Process { get; init; }

    public required string EffectiveDisplayId { get; init; }

    public required WindowLaunchMode Mode { get; init; }

    public WindowBounds? Bounds { get; init; }

    public required TimeSpan Timeout { get; init; }
}
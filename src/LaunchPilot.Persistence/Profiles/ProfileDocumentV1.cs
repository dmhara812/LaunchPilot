using LaunchPilot.Core.Enums;

namespace LaunchPilot.Persistence.Profiles;

// Explicit persistence DTOs prevent unrelated domain/runtime fields from
// silently changing the public file format.
internal sealed class ProfileDocumentV1
{
    public ProfileDocumentV1() { }

    public required int SchemaVersion { get; init; }

    public required ProfileV1? Profile { get; init; }
}

internal sealed class ProfileV1
{
    public ProfileV1() { }

    public required Guid Id { get; init; }

    public required string? Name { get; init; }

    public ApplicationV1?[]? Applications { get; init; } =
        Array.Empty<ApplicationV1>();
}

internal sealed class ApplicationV1
{
    public ApplicationV1() { }

    public required Guid Id { get; init; }

    public required string? Name { get; init; }

    public required string? ExecutablePath { get; init; }

    public string?[]? Arguments { get; init; } = Array.Empty<string>();

    public string? WorkingDirectory { get; init; }

    public bool IsEnabled { get; init; } = true;

    public TimeSpan DelayBeforeStart { get; init; } = TimeSpan.Zero;

    public PlacementV1? Placement { get; init; }
}

internal sealed class PlacementV1
{
    public PlacementV1() { }

    public required string? TargetDisplayId { get; init; }

    public WindowLaunchMode Mode { get; init; } = WindowLaunchMode.Normal;

    public MissingDisplayBehavior OnMissingDisplay { get; init; } =
        MissingDisplayBehavior.SkipPlacement;

    public BoundsV1? Bounds { get; init; }
}

internal sealed class BoundsV1
{
    public BoundsV1() { }

    public required int X { get; init; }

    public required int Y { get; init; }

    public required int Width { get; init; }

    public required int Height { get; init; }
}
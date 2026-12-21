namespace LaunchPilot.Core.Models;

public sealed record ApplicationLaunchItem
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required string ExecutablePath { get; init; }

    public IReadOnlyList<string> Arguments { get; init; }
        = Array.Empty<string>();

    public string? WorkingDirectory { get; init; }

    public bool IsEnabled { get; init; } = true;

    public TimeSpan DelayBeforeStart { get; init; }
        = TimeSpan.Zero;

    public WindowPlacement? Placement { get; init; }
}
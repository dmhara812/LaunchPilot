namespace LaunchPilot.Core.Models;

public sealed record WorkspaceProfile
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public IReadOnlyList<ApplicationLaunchItem> Applications
    {
        get;
        init;
    } = Array.Empty<ApplicationLaunchItem>();
}
namespace LaunchPilot.Core.Models.Runtime;

public sealed record ProcessLaunchRequest
{
    public required string ExecutablePath { get; init; }

    public IReadOnlyList<string> Arguments { get; init; }
        = Array.Empty<string>();

    public string? WorkingDirectory { get; init; }
}
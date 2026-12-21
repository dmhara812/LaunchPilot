namespace LaunchPilot.Core.Models;

/// <summary>
/// Defines window bounds in physical pixels relative
/// to the target display's working area.
/// </summary>
public sealed record WindowBounds(
    int X,
    int Y,
    int Width,
    int Height
);
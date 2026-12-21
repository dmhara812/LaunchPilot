namespace LaunchPilot.Core.Models.Runtime;

/// <summary>
/// Defines absolute bounds in physical pixels
/// within the virtual desktop coordinate system.
/// </summary>
public sealed record DesktopRectangle(
    int X,
    int Y,
    int Width,
    int Height
);
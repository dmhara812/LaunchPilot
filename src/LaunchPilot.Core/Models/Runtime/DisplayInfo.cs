namespace LaunchPilot.Core.Models.Runtime;

public sealed record DisplayInfo(
    string Id,
    string Name,
    DesktopRectangle Bounds,
    DesktopRectangle WorkingArea,
    bool IsPrimary
);
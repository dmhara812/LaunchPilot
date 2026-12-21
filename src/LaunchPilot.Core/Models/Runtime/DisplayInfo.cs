using LaunchPilot.Core.Enums;

namespace LaunchPilot.Core.Models.Runtime;

public sealed record DisplayInfo(
    string Id,
    string Name,
    DesktopRectangle Bounds,
    DesktopRectangle WorkingArea,
    bool IsPrimary)
{
    // OS-level source name, used for correlation and diagnostics.
    public string? SystemName { get; init; }

    public DisplayIdentityKind IdentityKind { get; init; }
        = DisplayIdentityKind.Transient;

    // A device-derived identity is best-effort and local to this system.
    // It can still change when the device or connection topology changes.
    public bool CanPersistIdentity =>
        IdentityKind is DisplayIdentityKind.MonitorDevicePath
            or DisplayIdentityKind.MirroredDevicePaths;
}
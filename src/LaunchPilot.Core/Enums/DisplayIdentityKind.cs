namespace LaunchPilot.Core.Enums;

public enum DisplayIdentityKind
{
    // GDI identifiers are not safe references for persisted workspaces.
    Transient = 0,
    MonitorDevicePath = 1,
    MirroredDevicePaths = 2
}
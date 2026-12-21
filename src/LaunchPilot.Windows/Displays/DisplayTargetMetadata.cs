namespace LaunchPilot.Windows.Displays;

internal sealed record DisplayTargetMetadata(
    string GdiName,
    string? DevicePath,
    string? FriendlyName);
    
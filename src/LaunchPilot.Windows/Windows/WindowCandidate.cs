namespace LaunchPilot.Windows.Windows;

internal readonly record struct WindowCandidate(
    nint Handle,
    uint ProcessId,
    bool IsVisible,
    bool HasOwner,
    bool IsToolWindow,
    bool IsCloaked)
{
    internal bool IsEligibleFor(int targetProcessId)
    {
        // This is a conservative candidate policy, not a guarantee that
        // a window is the application's definitive main window.
        return Handle != nint.Zero &&
               targetProcessId > 0 &&
               ProcessId == (uint)targetProcessId &&
               IsVisible &&
               !HasOwner &&
               !IsToolWindow &&
               !IsCloaked;
    }
}

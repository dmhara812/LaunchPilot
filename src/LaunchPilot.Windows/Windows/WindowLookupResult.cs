namespace LaunchPilot.Windows.Windows;

internal enum WindowLookupStatus
{
    Found,
    NoWindow,
    TimedOut,
    ProcessUnavailable,
    NativeFailure
}

internal sealed record WindowLookupResult(
    WindowLookupStatus Status,
    IReadOnlyList<nint> Handles,
    string? Message = null)
{
    internal static WindowLookupResult Found(IEnumerable<nint> handles)
    {
        var snapshot = handles
            .Where(handle => handle != nint.Zero)
            .Distinct()
            .OrderBy(handle => handle.ToInt64())
            .ToArray();

        if (snapshot.Length == 0)
        {
            return Empty(WindowLookupStatus.NoWindow);
        }

        // Snapshot only; the order must not be treated as a selection policy.
        return new WindowLookupResult(
            WindowLookupStatus.Found,
            Array.AsReadOnly(snapshot));
    }

    internal static WindowLookupResult Empty(
        WindowLookupStatus status,
        string? message = null)
    {
        return new WindowLookupResult(
            status,
            Array.Empty<nint>(),
            message);
    }
}

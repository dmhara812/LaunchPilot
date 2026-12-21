using System.Diagnostics;
using LaunchPilot.Core.Models.Runtime;

namespace LaunchPilot.Windows.Windows;

internal sealed class WindowsWindowLocator
{
    private readonly Func<ProcessIdentity, WindowLookupResult> _scan;
    private readonly TimeSpan _pollInterval;

    internal WindowsWindowLocator()
        : this(NativeWindowScanner.Scan, TimeSpan.FromMilliseconds(200))
    {
    }

    // The scan delegate allows deterministic unit tests without real HWNDs.
    internal WindowsWindowLocator(
        Func<ProcessIdentity, WindowLookupResult> scan,
        TimeSpan pollInterval)
    {
        ArgumentNullException.ThrowIfNull(scan);

        if (pollInterval <= TimeSpan.Zero ||
            pollInterval > TimeSpan.FromSeconds(1))
        {
            throw new ArgumentOutOfRangeException(nameof(pollInterval));
        }

        _scan = scan;
        _pollInterval = pollInterval;
    }

    internal Task<WindowLookupResult> WaitForWindowsAsync(
        ProcessIdentity identity,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);

        if (timeout < TimeSpan.Zero || timeout > TimeSpan.FromMinutes(5))
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        // Enumeration is synchronous; perform it away from the WPF dispatcher.
        return Task.Run(
            () => WaitCoreAsync(identity, timeout, cancellationToken),
            cancellationToken);
    }

    private async Task<WindowLookupResult> WaitCoreAsync(
        ProcessIdentity identity,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var result = _scan(identity);

            // Discovery is read-only, so cancellation after a scan is safe.
            cancellationToken.ThrowIfCancellationRequested();

            if (result.Status != WindowLookupStatus.NoWindow)
            {
                return result;
            }

            var remaining = timeout - timer.Elapsed;

            if (remaining <= TimeSpan.Zero)
            {
                return TimeoutResult();
            }

            var delay = remaining < _pollInterval
                ? remaining
                : _pollInterval;

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);

            if (timer.Elapsed >= timeout)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return TimeoutResult();
            }
        }
    }

    private static WindowLookupResult TimeoutResult()
    {
        return WindowLookupResult.Empty(
            WindowLookupStatus.TimedOut,
            "No eligible window was found during the requested lookup.");
    }
}

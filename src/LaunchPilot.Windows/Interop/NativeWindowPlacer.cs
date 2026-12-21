using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Windows.Interop;

namespace LaunchPilot.Windows.Windows;

internal static class NativeWindowPlacer
{
    private const uint MoveFlags =
        WindowPlacementNativeMethods.SwpNoZOrder |
        WindowPlacementNativeMethods.SwpNoActivate |
        WindowPlacementNativeMethods.SwpNoOwnerZOrder |
        WindowPlacementNativeMethods.SwpAsyncWindowPos;

    private static readonly TimeSpan PhaseTimeout =
        TimeSpan.FromSeconds(2);

    internal static Task<WindowPlacementResult> ApplyAsync(
        WindowPlacementRequest request,
        DisplayInfo display,
        nint window,
        CancellationToken cancellationToken)
    {
        // Keep the WPF dispatcher free. The synchronous DPI scope and
        // native verification loop run together on one worker thread.
        return Task.Run(() =>
        {
            try
            {
                return WindowPlacementDpiContext.Run(
                    () => ApplyCore(request, display, window, cancellationToken));
            }
            catch (Win32Exception exception)
            {
                return new WindowPlacementResult(
                    WindowPlacementStatus.Failed,
                    $"Native placement failed (error {exception.NativeErrorCode}).");
            }
        }, cancellationToken);
    }

    private static WindowPlacementResult ApplyCore(
        WindowPlacementRequest request,
        DisplayInfo display,
        nint window,
        CancellationToken cancellationToken)
    {
        var mutationAttempted = false;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!TryResolveTargetMonitor(display, out var targetMonitor))
            {
                return DisplayUnavailable();
            }

            WindowPlacementResult? Validate()
            {
                cancellationToken.ThrowIfCancellationRequested();

                var lookup = NativeWindowScanner.Scan(request.Process);

                if (lookup.Status == WindowLookupStatus.ProcessUnavailable)
                {
                    return new WindowPlacementResult(
                        WindowPlacementStatus.ProcessUnavailable,
                        "The process identity is no longer available.");
                }

                if (lookup.Status == WindowLookupStatus.NativeFailure)
                {
                    return Failed("Window ownership could not be verified.");
                }

                if (lookup.Handles.Count > 1)
                {
                    return Failed("Multiple eligible windows; placement is ambiguous.");
                }

                if (lookup.Status != WindowLookupStatus.Found ||
                    lookup.Handles.Count != 1 ||
                    lookup.Handles[0] != window)
                {
                    return new WindowPlacementResult(
                        WindowPlacementStatus.WindowNotFound,
                        "The original eligible window is no longer available.");
                }

                if (!TryResolveTargetMonitor(display, out var currentMonitor) ||
                    currentMonitor != targetMonitor)
                {
                    return DisplayUnavailable();
                }

                return null;
            }

            var invalid = Validate();

            if (invalid is not null)
            {
                return invalid;
            }

            var workingArea = WindowPlacementGeometry.GetWorkingArea(display);

            // Reject invalid custom placement before even restoring a window.
            if (request.Bounds is not null &&
                !WindowPlacementGeometry.TryBuildTarget(
                    workingArea, request.Bounds, default, out _))
            {
                return Failed("Custom window bounds are outside the target work area.");
            }

            // A minimized or maximized window must be restored before
            // SetWindowPos, otherwise its show state can override placement.
            if (WindowPlacementNativeMethods.IsIconic(window) ||
                WindowPlacementNativeMethods.IsZoomed(window))
            {
                invalid = Validate();

                if (invalid is not null)
                {
                    return invalid;
                }

                mutationAttempted = true;

                if (!WindowPlacementNativeMethods.ShowWindowAsync(
                        window, WindowPlacementNativeMethods.SwRestore))
                {
                    return Failed("Unable to request window restoration.");
                }

                if (!WaitForStableCondition(
                        () => IsNormal(window),
                        cancellationToken))
                {
                    return Failed("Window restoration was not confirmed.");
                }
            }

            invalid = Validate();

            if (invalid is not null)
            {
                return invalid;
            }

            if (!TryReadWindowRectangle(window, out var currentWindow) ||
                !WindowPlacementGeometry.TryBuildTarget(
                    workingArea, request.Bounds, currentWindow, out var target))
            {
                return Failed("Unable to calculate the requested window rectangle.");
            }

            // A per-monitor DPI change can cause the application to adjust
            // its rectangle after the first move. Retry at most once.
            var moved = false;

            for (var attempt = 0; attempt < 2; attempt++)
            {
                invalid = Validate();

                if (invalid is not null)
                {
                    return invalid;
                }

                mutationAttempted = true;

                if (!WindowPlacementNativeMethods.SetWindowPos(
                        window,
                        nint.Zero,
                        target.X,
                        target.Y,
                        target.Width,
                        target.Height,
                        MoveFlags))
                {
                    var error = Marshal.GetLastPInvokeError();
                    return Failed($"SetWindowPos failed (error {error}).");
                }

                moved = WaitForStableCondition(
                    () => IsNormal(window) &&
                          IsOnMonitor(window, targetMonitor) &&
                          TryReadWindowRectangle(window, out var actual) &&
                          actual.ApproximatelyEquals(target),
                    cancellationToken);

                if (moved)
                {
                    break;
                }
            }

            if (!moved)
            {
                return Failed("The requested window rectangle was not confirmed.");
            }

            invalid = Validate();

            if (invalid is not null)
            {
                return invalid;
            }

            if (request.Mode == WindowLaunchMode.Maximized)
            {
                mutationAttempted = true;

                if (!WindowPlacementNativeMethods.ShowWindowAsync(
                        window, WindowPlacementNativeMethods.SwShowMaximized))
                {
                    return Failed("Unable to request window maximization.");
                }

                if (!WaitForStableCondition(
                        () => WindowPlacementNativeMethods.IsZoomed(window) &&
                              !WindowPlacementNativeMethods.IsIconic(window) &&
                              IsOnMonitor(window, targetMonitor),
                        cancellationToken))
                {
                    return Failed("Maximized state on the target monitor was not confirmed.");
                }
            }

            invalid = Validate();

            if (invalid is not null)
            {
                return invalid;
            }

            // Read back again after the final ownership/topology check.
            var matches = request.Mode == WindowLaunchMode.Maximized
                ? WindowPlacementNativeMethods.IsZoomed(window) &&
                  !WindowPlacementNativeMethods.IsIconic(window) &&
                  IsOnMonitor(window, targetMonitor)
                : IsNormal(window) &&
                  IsOnMonitor(window, targetMonitor) &&
                  TryReadWindowRectangle(window, out var finalRectangle) &&
                  finalRectangle.ApproximatelyEquals(target);

            return matches
                ? new WindowPlacementResult(WindowPlacementStatus.Applied)
                : Failed("The final window state did not match the requested placement.");
        }
        catch (OperationCanceledException) when (mutationAttempted)
        {
            // A posted Win32 command cannot be rolled back reliably.
            return Failed("Placement was cancelled after an operation was attempted; the window may have changed.");
        }
    }

    internal static bool TryReadWindowRectangle(
        nint window,
        out PlacementRectangle rectangle)
    {
        rectangle = default;

        return WindowPlacementNativeMethods.GetWindowRect(
                   window, out var raw) &&
               PlacementRectangle.TryFromEdges(
                   raw.Left, raw.Top, raw.Right, raw.Bottom, out rectangle);
    }

    internal static bool TryResolveTargetMonitor(
        DisplayInfo display,
        out nint monitor)
    {
        monitor = nint.Zero;

        if (!WindowPlacementGeometry.HasValidGeometry(display) ||
            string.IsNullOrWhiteSpace(display.SystemName))
        {
            return false;
        }

        var bounds = WindowPlacementGeometry.GetDisplayBounds(display);

        var point = new WindowPlacementNativeMethods.Point(
            bounds.X + bounds.Width / 2,
            bounds.Y + bounds.Height / 2);

        var candidate = WindowPlacementNativeMethods.MonitorFromPoint(
            point,
            WindowPlacementNativeMethods.MonitorDefaultToNull);

        if (candidate == nint.Zero)
        {
            return false;
        }

        var info = new WindowPlacementNativeMethods.MonitorInfoEx
        {
            Size = (uint)Marshal.SizeOf<WindowPlacementNativeMethods.MonitorInfoEx>(),
            DeviceName = string.Empty
        };

        if (!WindowPlacementNativeMethods.GetMonitorInfo(candidate, ref info) ||
            !string.Equals(
                info.DeviceName,
                display.SystemName,
                StringComparison.OrdinalIgnoreCase) ||
            !PlacementRectangle.TryFromEdges(
                info.Monitor.Left, info.Monitor.Top,
                info.Monitor.Right, info.Monitor.Bottom, out var actualBounds) ||
            !PlacementRectangle.TryFromEdges(
                info.WorkArea.Left, info.WorkArea.Top,
                info.WorkArea.Right, info.WorkArea.Bottom, out var actualWorkArea) ||
            actualBounds != bounds ||
            actualWorkArea != WindowPlacementGeometry.GetWorkingArea(display))
        {
            return false;
        }

        // HMONITOR is valid only for the current topology.
        monitor = candidate;
        return true;
    }

    private static bool IsNormal(nint window)
    {
        return !WindowPlacementNativeMethods.IsIconic(window) &&
               !WindowPlacementNativeMethods.IsZoomed(window);
    }

    private static bool IsOnMonitor(nint window, nint monitor)
    {
        return monitor != nint.Zero &&
               WindowPlacementNativeMethods.MonitorFromWindow(
                   window,
                   WindowPlacementNativeMethods.MonitorDefaultToNull) == monitor;
    }

    private static bool WaitForStableCondition(
        Func<bool> predicate,
        CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();
        var consecutiveMatches = 0;

        do
        {
            cancellationToken.ThrowIfCancellationRequested();

            consecutiveMatches = predicate()
                ? consecutiveMatches + 1
                : 0;

            // Two samples avoid confirming a transient native state.
            if (consecutiveMatches >= 2)
            {
                return true;
            }

            if (cancellationToken.WaitHandle.WaitOne(50))
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
        while (timer.Elapsed < PhaseTimeout);

        return false;
    }

    private static WindowPlacementResult Failed(string message) =>
        new(WindowPlacementStatus.Failed, message);

    private static WindowPlacementResult DisplayUnavailable() =>
        new(
            WindowPlacementStatus.DisplayUnavailable,
            "The target display is unavailable or its geometry changed.");
}

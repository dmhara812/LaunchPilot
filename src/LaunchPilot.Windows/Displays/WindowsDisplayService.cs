using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using LaunchPilot.Core.Interfaces;
using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Windows.Interop;

namespace LaunchPilot.Windows.Displays;

public sealed class WindowsDisplayService : IDisplayService
{
    public Task<IReadOnlyList<DisplayInfo>>
        GetConnectedDisplaysAsync(
            CancellationToken cancellationToken = default)
    {
        return Task.Run(
            () => CaptureDisplays(cancellationToken),
            cancellationToken);
    }

    private static IReadOnlyList<DisplayInfo> CaptureDisplays(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var previousDpiContext =
            DisplayNativeMethods.SetThreadDpiAwarenessContext(
                DisplayNativeMethods.PerMonitorAwareV2);

        if (previousDpiContext == nint.Zero)
        {
            throw new InvalidOperationException(
                "Unable to configure the thread DPI context.");
        }

        try
        {
            var geometry = EnumerateDisplays(cancellationToken);
            var targets = DisplayConfigReader.TryReadActiveTargets(cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            return DisplayIdentityResolver.Resolve(geometry, targets);
        }
        finally
        {
            // Restore the original DPI context before
            // releasing the worker thread.
            var restoredContext =
                DisplayNativeMethods.SetThreadDpiAwarenessContext(
                    previousDpiContext);

            if (restoredContext == nint.Zero)
            {
                throw new InvalidOperationException(
                    "Unable to restore the original DPI context.");
            }
        }
    }

    private static IReadOnlyList<DisplayInfo> EnumerateDisplays(
        CancellationToken cancellationToken)
    {
        var displays = new List<DisplayInfo>();

        Exception? callbackError = null;

        bool OnMonitor(
            nint monitor,
            nint deviceContext,
            ref DisplayNativeMethods.NativeRect monitorRect,
            nint data)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                var info = new DisplayNativeMethods.MonitorInfoEx
                {
                    Size = (uint)Marshal.SizeOf<
                        DisplayNativeMethods.MonitorInfoEx>(),

                    DeviceName = string.Empty
                };

                if (!DisplayNativeMethods.GetMonitorInfo(
                    monitor,
                    ref info))
                {
                    throw new InvalidOperationException(
                        "Unable to retrieve monitor information.");
                }

                if (string.IsNullOrWhiteSpace(info.DeviceName))
                {
                    throw new InvalidOperationException(
                        "Monitor device name is unavailable.");
                }

                var deviceName = info.DeviceName;

                var display = new DisplayInfo(
                    Id: $"gdi:{deviceName}",
                    Name: deviceName,
                    Bounds: ConvertRectangle(info.Monitor),
                    WorkingArea: ConvertRectangle(info.WorkArea),
                    IsPrimary:
                        (info.Flags &
                        DisplayNativeMethods.MonitorInfoPrimary) != 0
                )
                {
                    // Preserve the source name for DisplayConfig correlation.
                    SystemName = deviceName
                };

                displays.Add(display);

                return true;
            }
            catch (Exception exception)
            {
                // Do not propagate managed exceptions
                // across the native callback boundary.
                callbackError = exception;

                return false;
            }
        }

        var succeeded = DisplayNativeMethods.EnumDisplayMonitors(
            nint.Zero,
            nint.Zero,
            OnMonitor,
            nint.Zero);

        if (callbackError is not null)
        {
            ExceptionDispatchInfo
                .Capture(callbackError)
                .Throw();
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!succeeded)
        {
            throw new InvalidOperationException(
                "Unable to enumerate Windows displays.");
        }

        return displays
            .OrderByDescending(display => display.IsPrimary)
            .ThenBy(display => display.Bounds.X)
            .ThenBy(display => display.Bounds.Y)
            .ThenBy(display => display.Id, StringComparer.Ordinal)
            .ToList()
            .AsReadOnly();
    }

    private static DesktopRectangle ConvertRectangle(
        DisplayNativeMethods.NativeRect rectangle)
    {
        return new DesktopRectangle(
            X: rectangle.Left,
            Y: rectangle.Top,
            Width: rectangle.Right - rectangle.Left,
            Height: rectangle.Bottom - rectangle.Top
        );
    }
}
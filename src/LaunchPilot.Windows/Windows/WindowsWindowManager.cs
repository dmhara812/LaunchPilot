using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Interfaces;
using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Windows.Displays;

namespace LaunchPilot.Windows.Windows;

public sealed class WindowsWindowManager : IWindowManager
{
    private readonly IDisplayService _displayService;

    private readonly Func<
        ProcessIdentity,
        TimeSpan,
        CancellationToken,
        Task<WindowLookupResult>> _lookup;

    private readonly Func<
        WindowPlacementRequest,
        DisplayInfo,
        nint,
        CancellationToken,
        Task<WindowPlacementResult>> _apply;

    public WindowsWindowManager()
        : this(new WindowsDisplayService())
    {
    }

    public WindowsWindowManager(IDisplayService displayService)
        : this(
            displayService,
            new WindowsWindowLocator().WaitForWindowsAsync,
            NativeWindowPlacer.ApplyAsync)
    {
    }

    // Inject read/apply operations for unit tests without real HWNDs.
    internal WindowsWindowManager(
        IDisplayService displayService,
        Func<ProcessIdentity, TimeSpan, CancellationToken, Task<WindowLookupResult>> lookup,
        Func<WindowPlacementRequest, DisplayInfo, nint, CancellationToken, Task<WindowPlacementResult>> apply)
    {
        _displayService = displayService ??
            throw new ArgumentNullException(nameof(displayService));

        _lookup = lookup ??
            throw new ArgumentNullException(nameof(lookup));

        _apply = apply ??
            throw new ArgumentNullException(nameof(apply));
    }

    public async Task<WindowPlacementResult> ApplyPlacementAsync(
        WindowPlacementRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (request.Mode is not
            (WindowLaunchMode.Normal or WindowLaunchMode.Maximized))
        {
            return new WindowPlacementResult(
                WindowPlacementStatus.UnsupportedMode,
                "The requested window mode is not supported.");
        }

        if (request.Bounds is not null &&
            request.Mode != WindowLaunchMode.Normal)
        {
            return Failed("Custom window bounds require normal mode.");
        }

        if (request.Process is null ||
            request.Timeout < TimeSpan.Zero ||
            request.Timeout > TimeSpan.FromMinutes(5))
        {
            return Failed("The process or lookup timeout is invalid.");
        }

        if (string.IsNullOrWhiteSpace(request.EffectiveDisplayId))
        {
            return DisplayUnavailable();
        }

        try
        {
            var target = await FindDisplayAsync(
                request.EffectiveDisplayId,
                cancellationToken).ConfigureAwait(false);

            if (target is null)
            {
                return DisplayUnavailable();
            }

            if (!HasValidCustomBounds(request, target))
            {
                return Failed("Custom window bounds are outside the target work area.");
            }

            var lookup = await _lookup(
                request.Process,
                request.Timeout,
                cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            switch (lookup.Status)
            {
                case WindowLookupStatus.ProcessUnavailable:
                    return new WindowPlacementResult(
                        WindowPlacementStatus.ProcessUnavailable,
                        lookup.Message);

                case WindowLookupStatus.TimedOut:
                case WindowLookupStatus.NoWindow:
                    return new WindowPlacementResult(
                        WindowPlacementStatus.WindowNotFound,
                        lookup.Message);

                case WindowLookupStatus.NativeFailure:
                    return Failed(lookup.Message ?? "Window lookup failed.");

                case WindowLookupStatus.Found:
                    break;

                default:
                    return Failed("Unexpected window lookup result.");
            }

            if (lookup.Handles.Count == 0)
            {
                return new WindowPlacementResult(
                    WindowPlacementStatus.WindowNotFound);
            }

            if (lookup.Handles.Count != 1)
            {
                return Failed("Multiple eligible windows; placement is ambiguous.");
            }

            // The lookup may take time. Re-resolve the same display ID
            // before performing any operation against a real window.
            target = await FindDisplayAsync(
                request.EffectiveDisplayId,
                cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            if (target is null)
            {
                return DisplayUnavailable();
            }

            if (!HasValidCustomBounds(request, target))
            {
                return Failed("Custom window bounds no longer fit the target work area.");
            }

            return await _apply(
                request,
                target,
                lookup.Handles[0],
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (
            exception is System.ComponentModel.Win32Exception or
            InvalidOperationException)
        {
            return Failed("Windows could not complete the placement operation.");
        }
    }

    private async Task<DisplayInfo?> FindDisplayAsync(
        string displayId,
        CancellationToken cancellationToken)
    {
        var displays = await _displayService
            .GetConnectedDisplaysAsync(cancellationToken)
            .ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        var matches = displays.Where(display =>
            string.Equals(display.Id, displayId, StringComparison.Ordinal))
            .ToArray();

        return matches.Length == 1 &&
               WindowPlacementGeometry.HasValidGeometry(matches[0])
            ? matches[0]
            : null;
    }

    private static bool HasValidCustomBounds(
        WindowPlacementRequest request,
        DisplayInfo display)
    {
        return request.Bounds is null ||
               WindowPlacementGeometry.TryBuildTarget(
                   WindowPlacementGeometry.GetWorkingArea(display),
                   request.Bounds,
                   default,
                   out _);
    }

    private static WindowPlacementResult Failed(string message) =>
        new(WindowPlacementStatus.Failed, message);

    private static WindowPlacementResult DisplayUnavailable() =>
        new(
            WindowPlacementStatus.DisplayUnavailable,
            "The requested display is not available.");
}

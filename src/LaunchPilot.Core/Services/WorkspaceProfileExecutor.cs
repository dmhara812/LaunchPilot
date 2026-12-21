using System.ComponentModel;
using System.Security;
using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Interfaces;
using LaunchPilot.Core.Models;
using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Core.Validation;

namespace LaunchPilot.Core.Services;

public sealed class WorkspaceProfileExecutor : IWorkspaceProfileExecutor
{
    private readonly IDisplayService _displayService;
    private readonly IProcessLauncher _processLauncher;
    private readonly IWindowManager _windowManager;
    private readonly TimeSpan _windowTimeout;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
    private readonly WorkspaceProfileValidator _validator = new();

    private int _isRunning;

    public WorkspaceProfileExecutor(
        IDisplayService displayService,
        IProcessLauncher processLauncher,
        IWindowManager windowManager,
        TimeSpan? windowTimeout = null)
        : this(
            displayService,
            processLauncher,
            windowManager,
            windowTimeout ?? TimeSpan.FromSeconds(15),
            WaitDelayAsync)
    {
    }

    // An internal delay seam keeps unit tests deterministic without
    // adding dependencies on a timer implementation or test package.
    internal WorkspaceProfileExecutor(
        IDisplayService displayService,
        IProcessLauncher processLauncher,
        IWindowManager windowManager,
        TimeSpan windowTimeout,
        Func<TimeSpan, CancellationToken, Task> delayAsync)
    {
        _displayService = displayService ??
            throw new ArgumentNullException(nameof(displayService));

        _processLauncher = processLauncher ??
            throw new ArgumentNullException(nameof(processLauncher));

        _windowManager = windowManager ??
            throw new ArgumentNullException(nameof(windowManager));

        _delayAsync = delayAsync ??
            throw new ArgumentNullException(nameof(delayAsync));

        if (windowTimeout < TimeSpan.Zero ||
            windowTimeout > TimeSpan.FromMinutes(5))
        {
            throw new ArgumentOutOfRangeException(nameof(windowTimeout));
        }

        _windowTimeout = windowTimeout;
    }

    public async Task<WorkspaceExecutionResult> ExecuteAsync(
        WorkspaceProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        // Prevent overlapping launches through the same executor instance.
        // This guard is not a system-wide instance-management policy.
        if (Interlocked.CompareExchange(ref _isRunning, 1, 0) != 0)
        {
            return EmptyResult(profile.Id, WorkspaceExecutionStatus.Busy);
        }

        try
        {
            // The caller must not mutate collections concurrently while they
            // are being copied. Afterwards, execution uses a private snapshot.
            var snapshot = SnapshotProfile(profile);
            var errors = _validator.Validate(snapshot).ToArray();

            if (errors.Length != 0)
            {
                return new WorkspaceExecutionResult(
                    snapshot.Id,
                    WorkspaceExecutionStatus.InvalidProfile,
                    Array.Empty<ApplicationExecutionResult>(),
                    Array.AsReadOnly(errors));
            }

            var results = new List<ApplicationExecutionResult>(
                snapshot.Applications.Count);

            var cancelled = false;

            foreach (var item in snapshot.Applications)
            {
                if (!item.IsEnabled)
                {
                    results.Add(NewUnstartedResult(
                        item, ApplicationExecutionStatus.Disabled));

                    continue;
                }

                if (cancelled || cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;

                    results.Add(NewUnstartedResult(
                        item, ApplicationExecutionStatus.NotAttempted));

                    continue;
                }

                var result = await ExecuteItemAsync(
                    item, cancellationToken).ConfigureAwait(false);

                results.Add(result);

                if (result.Status == ApplicationExecutionStatus.Cancelled)
                {
                    cancelled = true;
                }
            }

            // If a cancellation arrives after all enabled work finished,
            // preserve the completed outcome rather than rewriting history.
            var status = cancelled
                ? WorkspaceExecutionStatus.Cancelled
                : results.Any(result => IsIssue(result.Status))
                    ? WorkspaceExecutionStatus.CompletedWithIssues
                    : WorkspaceExecutionStatus.Completed;

            return new WorkspaceExecutionResult(
                snapshot.Id,
                status,
                Array.AsReadOnly(results.ToArray()),
                Array.Empty<ProfileValidationError>());
        }
        finally
        {
            Volatile.Write(ref _isRunning, 0);
        }
    }

    private async Task<ApplicationExecutionResult> ExecuteItemAsync(
        ApplicationLaunchItem item,
        CancellationToken cancellationToken)
    {
        ProcessLaunchResult? launch = null;
        WindowPlacementResult? placementResult = null;

        var placement = item.Placement;
        var requestedDisplayId = placement?.TargetDisplayId;
        string? effectiveDisplayId = null;

        ApplicationExecutionResult Outcome(
            ApplicationExecutionStatus status,
            string? message = null)
        {
            return new ApplicationExecutionResult(
                item.Id,
                item.Name,
                status,
                launch,
                placementResult,
                requestedDisplayId,
                effectiveDisplayId,
                message);
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (item.DelayBeforeStart > TimeSpan.Zero)
            {
                await _delayAsync(
                    item.DelayBeforeStart,
                    cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();

            launch = await _processLauncher.StartAsync(
                new ProcessLaunchRequest
                {
                    ExecutablePath = item.ExecutablePath,
                    Arguments = item.Arguments,
                    WorkingDirectory = item.WorkingDirectory
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            return Outcome(
                ApplicationExecutionStatus.Cancelled,
                "Execution was cancelled during the launch stage.");
        }
        catch (Exception exception) when (IsOperationalFailure(exception))
        {
            return Outcome(
                ApplicationExecutionStatus.LaunchFailed,
                "The launch stage could not be completed.");
        }

        if (launch.Status == ProcessLaunchStatus.Failed)
        {
            return Outcome(
                ApplicationExecutionStatus.LaunchFailed,
                launch.Message);
        }

        if (launch.Status == ProcessLaunchStatus.StartedWithoutIdentity ||
            (launch.Status == ProcessLaunchStatus.Started &&
             launch.Process is null))
        {
            return Outcome(
                ApplicationExecutionStatus.LaunchedWithoutIdentity,
                launch.Message ?? "The process identity is unavailable.");
        }

        if (launch.Status != ProcessLaunchStatus.Started ||
            launch.Process is not { } identity)
        {
            return Outcome(
                ApplicationExecutionStatus.LaunchFailed,
                "Unexpected process launch result.");
        }

        if (placement is null)
        {
            // The requested launch is complete even if cancellation raced
            // with the successful external operation.
            return Outcome(ApplicationExecutionStatus.Launched);
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Refresh the topology per application, immediately before
            // resolving this operation's effective display.
            var displays = await _displayService.GetConnectedDisplaysAsync(
                cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            var resolution = ResolveDisplay(placement, displays);

            if (resolution.Display is not { } targetDisplay)
            {
                return Outcome(
                    ApplicationExecutionStatus.PlacementSkipped,
                    resolution.Message);
            }

            effectiveDisplayId = targetDisplay.Id;

            placementResult = await _windowManager.ApplyPlacementAsync(
                new WindowPlacementRequest
                {
                    Process = identity,
                    EffectiveDisplayId = effectiveDisplayId,
                    Mode = placement.Mode,
                    Bounds = placement.Bounds,
                    Timeout = _windowTimeout
                },
                cancellationToken).ConfigureAwait(false);

            if (placementResult.Status == WindowPlacementStatus.Applied)
            {
                return Outcome(
                    ApplicationExecutionStatus.PlacementApplied,
                    resolution.Message);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                // LP-006 can report a failed/partially applied operation
                // instead of throwing after a native command was attempted.
                return Outcome(
                    ApplicationExecutionStatus.Cancelled,
                    "Placement was interrupted; the window may have changed.");
            }

            return Outcome(
                ApplicationExecutionStatus.PlacementFailed,
                placementResult.Message);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            return Outcome(
                ApplicationExecutionStatus.Cancelled,
                "Execution was cancelled after the application was started.");
        }
        catch (Exception exception) when (IsOperationalFailure(exception))
        {
            return Outcome(
                ApplicationExecutionStatus.PlacementFailed,
                "The display or placement stage could not be completed.");
        }
    }

    private static DisplayResolution ResolveDisplay(
        WindowPlacement placement,
        IReadOnlyList<DisplayInfo> displays)
    {
        var requested = displays.Where(display =>
            string.Equals(
                display.Id,
                placement.TargetDisplayId,
                StringComparison.Ordinal)).ToArray();

        if (requested.Length == 1)
        {
            return new DisplayResolution(requested[0], null);
        }

        if (requested.Length > 1)
        {
            // A duplicated display identity is not a missing display.
            // Do not silently redirect an ambiguous request.
            return new DisplayResolution(
                null,
                "The requested display identity is ambiguous.");
        }

        if (placement.OnMissingDisplay == MissingDisplayBehavior.UsePrimaryDisplay)
        {
            var primary = displays.Where(display => display.IsPrimary).ToArray();

            if (primary.Length == 1 &&
                !string.IsNullOrWhiteSpace(primary[0].Id) &&
                displays.Count(display => string.Equals(
                    display.Id, primary[0].Id, StringComparison.Ordinal)) == 1)
            {
                return new DisplayResolution(
                    primary[0],
                    "The requested display was unavailable; the primary display was used.");
            }

            return new DisplayResolution(
                null,
                "The requested display was unavailable; no unique primary display was found.");
        }

        return new DisplayResolution(
            null,
            "The requested display was unavailable; placement was skipped.");
    }

    private static WorkspaceProfile SnapshotProfile(WorkspaceProfile profile)
    {
        if (profile.Applications is null)
        {
            // Keep invalid values intact so the existing validator can report
            // them instead of silently normalizing them into valid input.
            return profile;
        }

        var applications = profile.Applications.Select(item =>
        {
            if (item is null)
            {
                return null!;
            }

            return item with
            {
                Arguments = item.Arguments is null
                    ? null!
                    : Array.AsReadOnly(item.Arguments.ToArray())
            };
        }).ToArray();

        return profile with
        {
            Applications = Array.AsReadOnly(applications)
        };
    }

    private static async Task WaitDelayAsync(
        TimeSpan delay,
        CancellationToken cancellationToken)
    {
        // Split extremely long valid model delays into bounded timer calls;
        // no arbitrary upper limit is added to the existing profile contract.
        var remaining = delay;
        var maxChunk = TimeSpan.FromHours(24);

        while (remaining > TimeSpan.Zero)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var chunk = remaining > maxChunk ? maxChunk : remaining;

            await Task.Delay(chunk, cancellationToken).ConfigureAwait(false);

            remaining -= chunk;
        }
    }

    private static ApplicationExecutionResult NewUnstartedResult(
        ApplicationLaunchItem item,
        ApplicationExecutionStatus status)
    {
        return new ApplicationExecutionResult(
            item.Id,
            item.Name,
            status,
            RequestedDisplayId: item.Placement?.TargetDisplayId);
    }

    private static WorkspaceExecutionResult EmptyResult(
        Guid profileId,
        WorkspaceExecutionStatus status)
    {
        return new WorkspaceExecutionResult(
            profileId,
            status,
            Array.Empty<ApplicationExecutionResult>(),
            Array.Empty<ProfileValidationError>());
    }

    private static bool IsIssue(ApplicationExecutionStatus status)
    {
        return status is ApplicationExecutionStatus.LaunchFailed
            or ApplicationExecutionStatus.LaunchedWithoutIdentity
            or ApplicationExecutionStatus.PlacementSkipped
            or ApplicationExecutionStatus.PlacementFailed;
    }

    private static bool IsOperationalFailure(Exception exception)
    {
        // Isolate expected errors from dependencies; do not store raw
        // exception messages which may contain paths or other private data.
        return exception is Win32Exception
            or IOException
            or UnauthorizedAccessException
            or InvalidOperationException
            or ArgumentException
            or NotSupportedException
            or SecurityException
            or TimeoutException
            or OperationCanceledException;
    }

    private sealed record DisplayResolution(
        DisplayInfo? Display,
        string? Message);
}

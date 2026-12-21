using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Interfaces;
using LaunchPilot.Core.Models;
using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Core.Services;

namespace LaunchPilot.Core.Tests.Services;

public sealed class WorkspaceProfileExecutorTests
{
    private static readonly ProcessIdentity Identity =
        new(42, DateTimeOffset.UtcNow);

    [Fact]
    public async Task ExecuteAsync_InvalidProfile_PerformsNoOperations()
    {
        var h = new Harness();
        var profile = Profile(App("app")) with { Name = "" };

        var result = await h.CreateExecutor().ExecuteAsync(profile);

        Assert.Equal(WorkspaceExecutionStatus.InvalidProfile, result.Status);
        Assert.NotEmpty(result.ValidationErrors);
        Assert.Empty(result.Applications);
        Assert.Empty(h.Events);
    }

    [Fact]
    public async Task ExecuteAsync_EmptyProfile_Completes()
    {
        var h = new Harness();
        var profile = Profile();

        var result = await h.CreateExecutor().ExecuteAsync(profile);

        Assert.Equal(profile.Id, result.ProfileId);
        Assert.Equal(WorkspaceExecutionStatus.Completed, result.Status);
        Assert.Empty(result.Applications);
        Assert.Empty(result.ValidationErrors);
        Assert.Empty(h.Events);
    }

    [Fact]
    public async Task ExecuteAsync_DisabledItem_DoesNotDelayOrLaunch()
    {
        var h = new Harness();

        var disabled = App("disabled", Placement()) with
        {
            IsEnabled = false,
            DelayBeforeStart = TimeSpan.FromSeconds(5)
        };

        var result = await h.CreateExecutor().ExecuteAsync(Profile(disabled));

        Assert.Equal(WorkspaceExecutionStatus.Completed, result.Status);
        Assert.Equal(ApplicationExecutionStatus.Disabled, Assert.Single(result.Applications).Status);
        Assert.Empty(h.Events);
    }

    [Fact]
    public async Task ExecuteAsync_NoPlacement_LaunchesWithoutDisplayQuery()
    {
        var h = new Harness();
        var app = App("launcher");

        var result = await h.CreateExecutor().ExecuteAsync(Profile(app));

        Assert.Equal(WorkspaceExecutionStatus.Completed, result.Status);

        var item = Assert.Single(result.Applications);

        Assert.Equal(app.Id, item.ApplicationId);
        Assert.Equal(ApplicationExecutionStatus.Launched, item.Status);
        Assert.Equal(Identity, item.Launch?.Process);
        Assert.Null(item.Placement);

        Assert.Equal(new[] { "launch" }, h.Events);
    }

    [Fact]
    public async Task ExecuteAsync_EnabledItems_RespectsOrderAndDelay()
    {
        var h = new Harness();

        string[] arguments = ["", "hello world", "café"];

        var first = App("first", Placement()) with
        {
            Arguments = arguments,
            WorkingDirectory = @"C:\Test",
            DelayBeforeStart = TimeSpan.FromSeconds(2)
        };

        var second = App("second") with
        {
            DelayBeforeStart = TimeSpan.FromSeconds(3)
        };

        var result = await h.CreateExecutor().ExecuteAsync(Profile(first, second));

        Assert.Equal(WorkspaceExecutionStatus.Completed, result.Status);
        Assert.Equal(new[] { first.Id, second.Id }, result.Applications.Select(item => item.ApplicationId));

        Assert.Equal(
            new[] { "delay", "launch", "displays", "place", "delay", "launch" },
            h.Events);

        Assert.Equal(
            new[] { TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3) },
            h.Delays);

        Assert.Equal(first.ExecutablePath, h.LaunchRequests[0].ExecutablePath);
        Assert.Equal(arguments, h.LaunchRequests[0].Arguments.ToArray());
        Assert.Equal(first.WorkingDirectory, h.LaunchRequests[0].WorkingDirectory);

        var placement = Assert.Single(h.PlacementRequests);

        Assert.Equal(Identity, placement.Process);
        Assert.Equal("monitor:target", placement.EffectiveDisplayId);
        Assert.Equal(WindowLaunchMode.Normal, placement.Mode);
        Assert.Equal(first.Placement!.Bounds, placement.Bounds);
        Assert.Equal(TimeSpan.FromSeconds(8), placement.Timeout);
    }

    [Fact]
    public async Task ExecuteAsync_LaunchFails_ContinuesNextItem()
    {
        var h = new Harness();

        var first = App("first", Placement());
        var second = App("second");

        h.Launch = (request, _) => Task.FromResult(
            request.ExecutablePath == first.ExecutablePath
                ? ProcessLaunchResult.Failed("Simulated failure.")
                : ProcessLaunchResult.Started(Identity));

        var result = await h.CreateExecutor().ExecuteAsync(Profile(first, second));

        Assert.Equal(WorkspaceExecutionStatus.CompletedWithIssues, result.Status);

        Assert.Equal(
            new[]
            {
                ApplicationExecutionStatus.LaunchFailed,
                ApplicationExecutionStatus.Launched
            },
            result.Applications.Select(item => item.Status));

        Assert.Equal(new[] { "launch", "launch" }, h.Events);
    }

    [Fact]
    public async Task ExecuteAsync_StartedWithoutIdentity_DoesNotPlace()
    {
        var h = new Harness();

        h.Launch = (_, _) => Task.FromResult(
            ProcessLaunchResult.StartedWithoutIdentity("Identity unavailable."));

        var result = await h.CreateExecutor().ExecuteAsync(
            Profile(App("app", Placement())));

        Assert.Equal(WorkspaceExecutionStatus.CompletedWithIssues, result.Status);

        var item = Assert.Single(result.Applications);

        Assert.Equal(ApplicationExecutionStatus.LaunchedWithoutIdentity, item.Status);
        Assert.NotNull(item.Launch);
        Assert.Null(item.Launch.Process);
        Assert.Empty(h.PlacementRequests);
        Assert.Equal(new[] { "launch" }, h.Events);
    }

    [Fact]
    public async Task ExecuteAsync_MissingDisplaySkip_PreservesLaunch()
    {
        var h = new Harness();

        var result = await h.CreateExecutor().ExecuteAsync(
            Profile(App("app", Placement("monitor:missing"))));

        Assert.Equal(WorkspaceExecutionStatus.CompletedWithIssues, result.Status);

        var item = Assert.Single(result.Applications);

        Assert.Equal(ApplicationExecutionStatus.PlacementSkipped, item.Status);
        Assert.Equal("monitor:missing", item.RequestedDisplayId);
        Assert.Null(item.EffectiveDisplayId);
        Assert.Equal(Identity, item.Launch?.Process);
        Assert.Null(item.Placement);
        Assert.Empty(h.PlacementRequests);
    }

    [Fact]
    public async Task ExecuteAsync_MissingDisplayFallback_UsesUniquePrimary()
    {
        var h = new Harness();

        var placement = Placement(
            "monitor:missing",
            MissingDisplayBehavior.UsePrimaryDisplay);

        var app = App("app", placement);

        var result = await h.CreateExecutor().ExecuteAsync(Profile(app));

        Assert.Equal(WorkspaceExecutionStatus.Completed, result.Status);

        var item = Assert.Single(result.Applications);

        Assert.Equal(ApplicationExecutionStatus.PlacementApplied, item.Status);
        Assert.Equal("monitor:missing", item.RequestedDisplayId);
        Assert.Equal("monitor:primary", item.EffectiveDisplayId);
        Assert.Equal("monitor:primary", Assert.Single(h.PlacementRequests).EffectiveDisplayId);

        // The fallback must never mutate persisted configuration.
        Assert.Equal("monitor:missing", app.Placement!.TargetDisplayId);
    }

    [Fact]
    public async Task ExecuteAsync_FallbackWithoutUniquePrimary_SkipsPlacement()
    {
        var h = new Harness();

        h.GetDisplays = _ => Task.FromResult<IReadOnlyList<DisplayInfo>>(
            new[] { Display("monitor:other", false) });

        var app = App("app", Placement(
            "monitor:missing",
            MissingDisplayBehavior.UsePrimaryDisplay));

        var result = await h.CreateExecutor().ExecuteAsync(Profile(app));

        Assert.Equal(WorkspaceExecutionStatus.CompletedWithIssues, result.Status);
        Assert.Equal(ApplicationExecutionStatus.PlacementSkipped, Assert.Single(result.Applications).Status);
        Assert.Empty(h.PlacementRequests);
    }

    [Fact]
    public async Task ExecuteAsync_DuplicateRequestedId_DoesNotChooseArbitrarily()
    {
        var h = new Harness();

        h.GetDisplays = _ => Task.FromResult<IReadOnlyList<DisplayInfo>>(
            new[]
            {
                Display("monitor:target", false),
                Display("monitor:target", false),
                Display("monitor:primary", true)
            });

        var app = App("app", Placement(
            "monitor:target",
            MissingDisplayBehavior.UsePrimaryDisplay));

        var result = await h.CreateExecutor().ExecuteAsync(Profile(app));

        Assert.Equal(WorkspaceExecutionStatus.CompletedWithIssues, result.Status);
        Assert.Equal(ApplicationExecutionStatus.PlacementSkipped, Assert.Single(result.Applications).Status);
        Assert.Empty(h.PlacementRequests);
    }

    [Fact]
    public async Task ExecuteAsync_PlacementFails_ContinuesNextItem()
    {
        var h = new Harness();

        h.Place = (_, _) => Task.FromResult(
            new WindowPlacementResult(
                WindowPlacementStatus.WindowNotFound,
                "No eligible window."));

        var result = await h.CreateExecutor().ExecuteAsync(
            Profile(App("first", Placement()), App("second")));

        Assert.Equal(WorkspaceExecutionStatus.CompletedWithIssues, result.Status);

        Assert.Equal(ApplicationExecutionStatus.PlacementFailed, result.Applications[0].Status);
        Assert.Equal(WindowPlacementStatus.WindowNotFound, result.Applications[0].Placement?.Status);
        Assert.Equal(Identity, result.Applications[0].Launch?.Process);
        Assert.Equal(ApplicationExecutionStatus.Launched, result.Applications[1].Status);
    }

    [Fact]
    public async Task ExecuteAsync_DisplayServiceThrows_ContinuesNextItem()
    {
        var h = new Harness();

        h.GetDisplays = _ => throw new IOException("Simulated display query failure.");

        var result = await h.CreateExecutor().ExecuteAsync(
            Profile(App("first", Placement()), App("second")));

        Assert.Equal(WorkspaceExecutionStatus.CompletedWithIssues, result.Status);
        Assert.Equal(ApplicationExecutionStatus.PlacementFailed, result.Applications[0].Status);
        Assert.Equal(Identity, result.Applications[0].Launch?.Process);
        Assert.Equal(ApplicationExecutionStatus.Launched, result.Applications[1].Status);
        Assert.Empty(h.PlacementRequests);
    }

    [Fact]
    public async Task ExecuteAsync_PreCancelled_MarksEnabledItemsNotAttempted()
    {
        var h = new Harness();

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var result = await h.CreateExecutor().ExecuteAsync(
            Profile(App("first"), App("disabled") with { IsEnabled = false }, App("third")),
            cancellation.Token);

        Assert.Equal(WorkspaceExecutionStatus.Cancelled, result.Status);

        Assert.Equal(
            new[]
            {
                ApplicationExecutionStatus.NotAttempted,
                ApplicationExecutionStatus.Disabled,
                ApplicationExecutionStatus.NotAttempted
            },
            result.Applications.Select(item => item.Status));

        Assert.Empty(h.Events);
    }

    [Fact]
    public async Task ExecuteAsync_CancelledDuringDelay_DoesNotLaunch()
    {
        var h = new Harness();

        using var cancellation = new CancellationTokenSource();

        h.Delay = (_, token) =>
        {
            cancellation.Cancel();
            return Task.FromCanceled(token);
        };

        var first = App("first") with { DelayBeforeStart = TimeSpan.FromSeconds(2) };

        var result = await h.CreateExecutor().ExecuteAsync(
            Profile(first, App("second")), cancellation.Token);

        Assert.Equal(WorkspaceExecutionStatus.Cancelled, result.Status);
        Assert.Equal(ApplicationExecutionStatus.Cancelled, result.Applications[0].Status);
        Assert.Equal(ApplicationExecutionStatus.NotAttempted, result.Applications[1].Status);
        Assert.Equal(new[] { "delay" }, h.Events);
    }

    [Fact]
    public async Task ExecuteAsync_CancelledAfterLaunch_PreservesIdentity()
    {
        var h = new Harness();

        using var cancellation = new CancellationTokenSource();

        h.Launch = (_, _) =>
        {
            cancellation.Cancel();
            return Task.FromResult(ProcessLaunchResult.Started(Identity));
        };

        var result = await h.CreateExecutor().ExecuteAsync(
            Profile(App("first", Placement()), App("second")), cancellation.Token);

        Assert.Equal(WorkspaceExecutionStatus.Cancelled, result.Status);
        Assert.Equal(ApplicationExecutionStatus.Cancelled, result.Applications[0].Status);
        Assert.Equal(Identity, result.Applications[0].Launch?.Process);
        Assert.Equal(ApplicationExecutionStatus.NotAttempted, result.Applications[1].Status);
        Assert.Equal(new[] { "launch" }, h.Events);
    }

    [Fact]
    public async Task ExecuteAsync_CancelledDuringPlacement_PreservesNativeResult()
    {
        var h = new Harness();

        using var cancellation = new CancellationTokenSource();

        h.Place = (_, _) =>
        {
            cancellation.Cancel();

            return Task.FromResult(
                new WindowPlacementResult(
                    WindowPlacementStatus.Failed,
                    "Native operation may have changed the window."));
        };

        var result = await h.CreateExecutor().ExecuteAsync(
            Profile(App("first", Placement()), App("second")), cancellation.Token);

        Assert.Equal(WorkspaceExecutionStatus.Cancelled, result.Status);

        var item = result.Applications[0];

        Assert.Equal(ApplicationExecutionStatus.Cancelled, item.Status);
        Assert.Equal(Identity, item.Launch?.Process);
        Assert.Equal(WindowPlacementStatus.Failed, item.Placement?.Status);
        Assert.Equal(ApplicationExecutionStatus.NotAttempted, result.Applications[1].Status);
    }

    [Fact]
    public async Task ExecuteAsync_OverlappingExecution_ReturnsBusyAndReleasesGuard()
    {
        var h = new Harness();

        var entered = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var release = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        h.Launch = async (_, _) =>
        {
            entered.TrySetResult(true);
            await release.Task;
            return ProcessLaunchResult.Started(Identity);
        };

        var executor = h.CreateExecutor();
        var profile = Profile(App("app"));

        var pending = executor.ExecuteAsync(profile);

        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var busy = await executor.ExecuteAsync(profile);

            Assert.Equal(WorkspaceExecutionStatus.Busy, busy.Status);
            Assert.Empty(busy.Applications);
            Assert.Single(h.LaunchRequests);
        }
        finally
        {
            release.TrySetResult(true);
        }

        Assert.Equal(WorkspaceExecutionStatus.Completed, (await pending).Status);

        var next = await executor.ExecuteAsync(profile);

        Assert.Equal(WorkspaceExecutionStatus.Completed, next.Status);
        Assert.Equal(2, h.LaunchRequests.Count);
    }

    [Fact]
    public async Task ExecuteAsync_TopologyChanges_RefreshesForEachApplication()
    {
        var h = new Harness();
        var queries = 0;

        h.GetDisplays = _ => Task.FromResult<IReadOnlyList<DisplayInfo>>(
            ++queries == 1
                ? new[] { Display("monitor:target", true) }
                : new[] { Display("monitor:new-primary", true) });

        var placement = Placement(
            "monitor:target",
            MissingDisplayBehavior.UsePrimaryDisplay);

        var result = await h.CreateExecutor().ExecuteAsync(
            Profile(App("first", placement), App("second", placement)));

        Assert.Equal(WorkspaceExecutionStatus.Completed, result.Status);
        Assert.Equal(2, queries);

        Assert.Equal(
            new[] { "monitor:target", "monitor:new-primary" },
            h.PlacementRequests.Select(request => request.EffectiveDisplayId));
    }

    [Fact]
    public async Task ExecuteAsync_UnsupportedFullscreen_PreservesLaunchAndFailure()
    {
        var h = new Harness();

        h.Place = (_, _) => Task.FromResult(
            new WindowPlacementResult(WindowPlacementStatus.UnsupportedMode));

        var app = App("app", Placement() with
        {
            Mode = WindowLaunchMode.Fullscreen,
            Bounds = null
        });

        var result = await h.CreateExecutor().ExecuteAsync(Profile(app));

        Assert.Equal(WorkspaceExecutionStatus.CompletedWithIssues, result.Status);

        var item = Assert.Single(result.Applications);

        Assert.Equal(ApplicationExecutionStatus.PlacementFailed, item.Status);
        Assert.Equal(Identity, item.Launch?.Process);
        Assert.Equal(WindowPlacementStatus.UnsupportedMode, item.Placement?.Status);
    }

    [Fact]
    public async Task ExecuteAsync_CollectionsChangeAfterSnapshot_UsesValidatedCopy()
    {
        var h = new Harness();
        var arguments = new List<string> { "original" };

        var applications = new List<ApplicationLaunchItem>
        {
            App("first"),
            App("second") with { Arguments = arguments }
        };

        var profile = Profile() with { Applications = applications };

        h.Launch = (_, _) =>
        {
            // Mutate caller-owned collections after execution began.
            arguments[0] = "changed";
            applications.Add(App("unexpected"));

            return Task.FromResult(ProcessLaunchResult.Started(Identity));
        };

        var result = await h.CreateExecutor().ExecuteAsync(profile);

        Assert.Equal(WorkspaceExecutionStatus.Completed, result.Status);
        Assert.Equal(2, result.Applications.Count);
        Assert.Equal(2, h.LaunchRequests.Count);
        Assert.Equal("original", Assert.Single(h.LaunchRequests[1].Arguments));
    }

    private static WorkspaceProfile Profile(params ApplicationLaunchItem[] items) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = "Test workspace",
            Applications = items
        };

    private static ApplicationLaunchItem App(
        string name,
        WindowPlacement? placement = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            ExecutablePath = $@"C:\Test\{name}.exe",
            Placement = placement
        };

    private static WindowPlacement Placement(
        string id = "monitor:target",
        MissingDisplayBehavior behavior = MissingDisplayBehavior.SkipPlacement) =>
        new()
        {
            TargetDisplayId = id,
            Mode = WindowLaunchMode.Normal,
            OnMissingDisplay = behavior,
            Bounds = new WindowBounds(20, 30, 640, 480)
        };

    private static DisplayInfo Display(string id, bool primary) =>
        new(
            id,
            "Fake display",
            new(0, 0, 1920, 1080),
            new(0, 0, 1920, 1032),
            primary);

    private sealed class Harness
    {
        public List<string> Events { get; } = new();

        public List<TimeSpan> Delays { get; } = new();

        public List<ProcessLaunchRequest> LaunchRequests { get; } = new();

        public List<WindowPlacementRequest> PlacementRequests { get; } = new();

        public Func<TimeSpan, CancellationToken, Task> Delay { get; set; } =
            (_, _) => Task.CompletedTask;

        public Func<ProcessLaunchRequest, CancellationToken, Task<ProcessLaunchResult>>
            Launch { get; set; } =
                (_, _) => Task.FromResult(ProcessLaunchResult.Started(Identity));

        public Func<CancellationToken, Task<IReadOnlyList<DisplayInfo>>>
            GetDisplays { get; set; } =
                _ => Task.FromResult<IReadOnlyList<DisplayInfo>>(new[]
                {
                    Display("monitor:target", false),
                    Display("monitor:primary", true)
                });

        public Func<WindowPlacementRequest, CancellationToken, Task<WindowPlacementResult>>
            Place { get; set; } =
                (_, _) => Task.FromResult(
                    new WindowPlacementResult(WindowPlacementStatus.Applied));

        public WorkspaceProfileExecutor CreateExecutor()
        {
            var displayService = new StubDisplayService(token =>
            {
                Events.Add("displays");
                return GetDisplays(token);
            });

            var launcher = new StubProcessLauncher((request, token) =>
            {
                Events.Add("launch");
                LaunchRequests.Add(request);
                return Launch(request, token);
            });

            var manager = new StubWindowManager((request, token) =>
            {
                Events.Add("place");
                PlacementRequests.Add(request);
                return Place(request, token);
            });

            return new WorkspaceProfileExecutor(
                displayService,
                launcher,
                manager,
                TimeSpan.FromSeconds(8),
                (delay, token) =>
                {
                    Events.Add("delay");
                    Delays.Add(delay);
                    return Delay(delay, token);
                });
        }
    }

    private sealed class StubDisplayService(
        Func<CancellationToken, Task<IReadOnlyList<DisplayInfo>>> get)
        : IDisplayService
    {
        public Task<IReadOnlyList<DisplayInfo>> GetConnectedDisplaysAsync(
            CancellationToken cancellationToken = default) =>
                get(cancellationToken);
    }

    private sealed class StubProcessLauncher(
        Func<ProcessLaunchRequest, CancellationToken, Task<ProcessLaunchResult>> start)
        : IProcessLauncher
    {
        public Task<ProcessLaunchResult> StartAsync(
            ProcessLaunchRequest request,
            CancellationToken cancellationToken = default) =>
                start(request, cancellationToken);
    }

    private sealed class StubWindowManager(
        Func<WindowPlacementRequest, CancellationToken, Task<WindowPlacementResult>> place)
        : IWindowManager
    {
        public Task<WindowPlacementResult> ApplyPlacementAsync(
            WindowPlacementRequest request,
            CancellationToken cancellationToken = default) =>
                place(request, cancellationToken);
    }
}
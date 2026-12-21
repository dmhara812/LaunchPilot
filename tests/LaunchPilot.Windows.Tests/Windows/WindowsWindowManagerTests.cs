using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Interfaces;
using LaunchPilot.Core.Models;
using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Windows.Windows;

namespace LaunchPilot.Windows.Tests.Windows;

public sealed class WindowsWindowManagerTests
{
    private static readonly ProcessIdentity Identity =
        new(42, DateTimeOffset.UtcNow);

    private static DisplayInfo CreateDisplay(int x = -1920) =>
        new(
            "monitor:test",
            "Test display",
            new(x, 0, 1920, 1080),
            new(x, 0, 1920, 1032),
            false)
        {
            SystemName = @"\\.\DISPLAY9"
        };

    private static WindowPlacementRequest CreateRequest(
        WindowLaunchMode mode = WindowLaunchMode.Normal,
        WindowBounds? bounds = null) =>
        new()
        {
            Process = Identity,
            EffectiveDisplayId = "monitor:test",
            Mode = mode,
            Bounds = bounds,
            Timeout = TimeSpan.FromSeconds(3)
        };

    [Fact]
    public async Task ApplyPlacementAsync_Fullscreen_RejectsBeforeLookup()
    {
        var displays = new StubDisplayService();
        var manager = CreateManager(displays);

        var result = await manager.ApplyPlacementAsync(
            CreateRequest(WindowLaunchMode.Fullscreen));

        Assert.Equal(WindowPlacementStatus.UnsupportedMode, result.Status);
        Assert.Equal(0, displays.Calls);
    }

    [Fact]
    public async Task ApplyPlacementAsync_MissingDisplay_DoesNotLookupWindow()
    {
        var displays = new StubDisplayService(Array.Empty<DisplayInfo>());
        var manager = CreateManager(displays);

        var result = await manager.ApplyPlacementAsync(CreateRequest());

        Assert.Equal(WindowPlacementStatus.DisplayUnavailable, result.Status);
        Assert.Equal(1, displays.Calls);
    }

    [Fact]
    public async Task ApplyPlacementAsync_MultipleCandidates_DoesNotApply()
    {
        var displays = new StubDisplayService(new[] { CreateDisplay() });

        var manager = CreateManager(
            displays,
            WindowLookupResult.Found(new nint[] { 10, 20 }));

        var result = await manager.ApplyPlacementAsync(CreateRequest());

        Assert.Equal(WindowPlacementStatus.Failed, result.Status);
        Assert.Contains("Multiple", result.Message!);
        Assert.Equal(1, displays.Calls);
    }

    [Theory]
    [InlineData("timeout", WindowPlacementStatus.WindowNotFound)]
    [InlineData("unavailable", WindowPlacementStatus.ProcessUnavailable)]
    [InlineData("native", WindowPlacementStatus.Failed)]
    public async Task ApplyPlacementAsync_LookupFails_MapsStatus(
        string scenario,
        WindowPlacementStatus expected)
    {
        var lookupStatus = scenario switch
        {
            "timeout" => WindowLookupStatus.TimedOut,
            "unavailable" => WindowLookupStatus.ProcessUnavailable,
            _ => WindowLookupStatus.NativeFailure
        };

        var displays = new StubDisplayService(new[] { CreateDisplay() });

        var manager = CreateManager(
            displays,
            WindowLookupResult.Empty(lookupStatus));

        var result = await manager.ApplyPlacementAsync(CreateRequest());

        Assert.Equal(expected, result.Status);
        Assert.Equal(1, displays.Calls);
    }

    [Fact]
    public async Task ApplyPlacementAsync_DisplayChanges_UsesRefreshedGeometry()
    {
        var initial = CreateDisplay();
        var refreshed = CreateDisplay(1920);

        var displays = new StubDisplayService(
            new[] { initial },
            new[] { refreshed });

        var request = CreateRequest();
        var applied = false;

        var manager = new WindowsWindowManager(
            displays,
            (process, timeout, _) =>
            {
                Assert.Equal(Identity, process);
                Assert.Equal(request.Timeout, timeout);

                return Task.FromResult(
                    WindowLookupResult.Found(new nint[] { 10 }));
            },
            (actualRequest, target, window, _) =>
            {
                Assert.Same(request, actualRequest);
                Assert.Same(refreshed, target);
                Assert.Equal((nint)10, window);
                applied = true;

                return Task.FromResult(
                    new WindowPlacementResult(WindowPlacementStatus.Applied));
            });

        var result = await manager.ApplyPlacementAsync(request);

        Assert.Equal(WindowPlacementStatus.Applied, result.Status);
        Assert.True(applied);
        Assert.Equal(2, displays.Calls);
    }

    [Fact]
    public async Task ApplyPlacementAsync_DisplayDisappears_DoesNotApply()
    {
        var displays = new StubDisplayService(
            new[] { CreateDisplay() },
            Array.Empty<DisplayInfo>());

        var manager = CreateManager(
            displays,
            WindowLookupResult.Found(new nint[] { 10 }));

        var result = await manager.ApplyPlacementAsync(CreateRequest());

        Assert.Equal(WindowPlacementStatus.DisplayUnavailable, result.Status);
        Assert.Equal(2, displays.Calls);
    }

    [Fact]
    public async Task ApplyPlacementAsync_CustomBoundsDoNotFit_DoesNotLookup()
    {
        var displays = new StubDisplayService(new[] { CreateDisplay() });
        var manager = CreateManager(displays);

        var result = await manager.ApplyPlacementAsync(
            CreateRequest(bounds: new WindowBounds(1800, 0, 640, 480)));

        Assert.Equal(WindowPlacementStatus.Failed, result.Status);
        Assert.Equal(1, displays.Calls);
    }

    [Fact]
    public async Task ApplyPlacementAsync_PreCancelled_ThrowsCancellation()
    {
        var displays = new StubDisplayService();
        var manager = CreateManager(displays);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => manager.ApplyPlacementAsync(
                CreateRequest(),
                cancellation.Token));

        Assert.Equal(0, displays.Calls);
    }

    [Fact]
    public async Task ApplyPlacementAsync_MaximizedWithBounds_RejectsRequest()
    {
        var displays = new StubDisplayService();
        var manager = CreateManager(displays);

        var result = await manager.ApplyPlacementAsync(
            CreateRequest(
                WindowLaunchMode.Maximized,
                new WindowBounds(0, 0, 640, 480)));

        Assert.Equal(WindowPlacementStatus.Failed, result.Status);
        Assert.Equal(0, displays.Calls);
    }

    private static WindowsWindowManager CreateManager(
        StubDisplayService displays,
        WindowLookupResult? lookup = null)
    {
        return new WindowsWindowManager(
            displays,
            (_, _, _) => Task.FromResult(
                lookup ?? throw new Xunit.Sdk.XunitException("Unexpected lookup.")),
            (_, _, _, _) => throw new Xunit.Sdk.XunitException("Unexpected placement."));
    }

    private sealed class StubDisplayService : IDisplayService
    {
        private readonly Queue<IReadOnlyList<DisplayInfo>> _snapshots;

        public int Calls { get; private set; }

        public StubDisplayService(params IReadOnlyList<DisplayInfo>[] snapshots)
        {
            _snapshots = new Queue<IReadOnlyList<DisplayInfo>>(snapshots);
        }

        public Task<IReadOnlyList<DisplayInfo>> GetConnectedDisplaysAsync(
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;

            if (_snapshots.Count == 0)
            {
                throw new Xunit.Sdk.XunitException("Unexpected display query.");
            }

            return Task.FromResult(_snapshots.Dequeue());
        }
    }
}
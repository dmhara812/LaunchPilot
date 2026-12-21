using LaunchPilot.Core.Models;
using LaunchPilot.Windows.Windows;

namespace LaunchPilot.Windows.Tests.Windows;

public sealed class WindowPlacementGeometryTests
{
    [Theory]
    [InlineData(-1920, 0, 1920, 1128, -1820, 50)]
    [InlineData(0, 48, 1920, 1032, 100, 98)]
    public void TryBuildTarget_CustomBounds_UseWorkingAreaOrigin(
        int left,
        int top,
        int width,
        int height,
        int expectedX,
        int expectedY)
    {
        var area = new PlacementRectangle(left, top, width, height);
        var bounds = new WindowBounds(100, 50, 640, 480);

        var success = WindowPlacementGeometry.TryBuildTarget(
            area, bounds, default, out var target);

        Assert.True(success);
        Assert.Equal(
            new PlacementRectangle(expectedX, expectedY, 640, 480),
            target);
    }

    [Theory]
    [InlineData(-1, 20, 640, 480)]
    [InlineData(1800, 20, 640, 480)]
    [InlineData(0, 0, 0, 480)]
    [InlineData(0, 900, 640, 480)]
    public void TryBuildTarget_InvalidBounds_RejectsRequest(
        int x,
        int y,
        int width,
        int height)
    {
        var area = new PlacementRectangle(-1920, 0, 1920, 1128);

        var success = WindowPlacementGeometry.TryBuildTarget(
            area,
            new WindowBounds(x, y, width, height),
            default,
            out _);

        Assert.False(success);
    }

    [Fact]
    public void TryBuildTarget_NoBounds_CentersRestoredWindow()
    {
        var area = new PlacementRectangle(-1920, 40, 1920, 1080);
        var current = new PlacementRectangle(300, 200, 800, 600);

        var success = WindowPlacementGeometry.TryBuildTarget(
            area, null, current, out var target);

        Assert.True(success);
        Assert.Equal(new PlacementRectangle(-1360, 280, 800, 600), target);
    }

    [Fact]
    public void TryBuildTarget_OversizedWindow_ClampsToWorkingArea()
    {
        var area = new PlacementRectangle(0, 48, 1280, 720);
        var current = new PlacementRectangle(-200, 0, 1600, 1000);

        var success = WindowPlacementGeometry.TryBuildTarget(
            area, null, current, out var target);

        Assert.True(success);
        Assert.Equal(area, target);
    }

    [Fact]
    public void TryBuildTarget_OverflowingWorkingArea_RejectsRequest()
    {
        var area = new PlacementRectangle(int.MaxValue - 10, 0, 100, 100);
        var current = new PlacementRectangle(0, 0, 50, 50);

        Assert.False(WindowPlacementGeometry.TryBuildTarget(
            area, null, current, out _));
    }
}
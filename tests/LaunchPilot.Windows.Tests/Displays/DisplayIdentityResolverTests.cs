using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Windows.Displays;

namespace LaunchPilot.Windows.Tests.Displays;

public sealed class DisplayIdentityResolverTests
{
    [Fact]
    public void Resolve_SameDevicePathWithDifferentGdiNames_KeepsIdentity()
    {
        var first = Assert.Single(DisplayIdentityResolver.Resolve(
            new[] { CreateDisplay("DISPLAY1", true) },
            new[]
            {
                new DisplayTargetMetadata("DISPLAY1", "device-path-a", "Monitor A")
            }));

        var second = Assert.Single(DisplayIdentityResolver.Resolve(
            new[] { CreateDisplay("DISPLAY3", true) },
            new[]
            {
                new DisplayTargetMetadata("display3", "DEVICE-PATH-A", "Monitor A")
            }));

        Assert.Equal(first.Id, second.Id);
        Assert.Equal("Monitor A", second.Name);
        Assert.Equal("DISPLAY3", second.SystemName);
        Assert.Equal(DisplayIdentityKind.MonitorDevicePath, second.IdentityKind);
        Assert.True(second.CanPersistIdentity);
        Assert.StartsWith("monitor:", second.Id);
    }

    [Fact]
    public void Resolve_SameFriendlyNameWithDifferentPaths_KeepsDistinctIdentities()
    {
        var displays = DisplayIdentityResolver.Resolve(
            new[] { CreateDisplay("DISPLAY1", true), CreateDisplay("DISPLAY2") },
            new[]
            {
                new DisplayTargetMetadata("DISPLAY1", "device-path-a", "Same Model"),
                new DisplayTargetMetadata("DISPLAY2", "device-path-b", "Same Model")
            });

        Assert.Equal(2, displays.Count);
        Assert.NotEqual(displays[0].Id, displays[1].Id);
        Assert.All(displays, display => Assert.True(display.CanPersistIdentity));
    }

    [Fact]
    public void Resolve_MirroredTargetsInDifferentOrder_KeepsGroupIdentity()
    {
        var geometry = new[] { CreateDisplay("DISPLAY1", true) };

        var targets = new[]
        {
            new DisplayTargetMetadata("DISPLAY1", "device-path-a", "Monitor A"),
            new DisplayTargetMetadata("DISPLAY1", "device-path-b", "Monitor B")
        };

        var first = Assert.Single(DisplayIdentityResolver.Resolve(geometry, targets));
        var second = Assert.Single(DisplayIdentityResolver.Resolve(
            geometry,
            targets.Reverse().ToArray()));

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(DisplayIdentityKind.MirroredDevicePaths, first.IdentityKind);
        Assert.True(first.CanPersistIdentity);
        Assert.StartsWith("clone:", first.Id);
        Assert.Contains("Monitor A", first.Name);
        Assert.Contains("Monitor B", first.Name);
    }

    [Fact]
    public void Resolve_MissingDevicePath_UsesTransientIdentity()
    {
        var display = Assert.Single(DisplayIdentityResolver.Resolve(
            new[] { CreateDisplay("DISPLAY1", true) },
            new[]
            {
                new DisplayTargetMetadata("DISPLAY1", null, "Monitor A")
            }));

        Assert.Equal("gdi:DISPLAY1", display.Id);
        Assert.Equal("Monitor A", display.Name);
        Assert.Equal(DisplayIdentityKind.Transient, display.IdentityKind);
        Assert.False(display.CanPersistIdentity);
    }

    [Fact]
    public void Resolve_UnavailableMetadata_PreservesGeometry()
    {
        var geometry = new[]
        {
            CreateDisplay("DISPLAY1", true),
            CreateDisplay("DISPLAY2")
        };

        var displays = DisplayIdentityResolver.Resolve(geometry, targets: null);

        Assert.Equal(2, displays.Count);
        Assert.Equal(geometry[0].Bounds, displays[0].Bounds);
        Assert.Equal(geometry[1].WorkingArea, displays[1].WorkingArea);
        Assert.All(displays, display => Assert.False(display.CanPersistIdentity));
    }

    [Fact]
    public void Resolve_InconsistentTopology_DoesNotAssignDeviceIds()
    {
        var displays = DisplayIdentityResolver.Resolve(
            new[] { CreateDisplay("DISPLAY1", true), CreateDisplay("DISPLAY2") },
            new[]
            {
                new DisplayTargetMetadata("DISPLAY1", "device-path-a", "Monitor A"),
                new DisplayTargetMetadata("DISPLAY3", "device-path-c", "Monitor C")
            });

        Assert.Equal(2, displays.Count);
        Assert.All(displays, display => Assert.False(display.CanPersistIdentity));
    }

    [Fact]
    public void Resolve_GdiOnlyPseudoMonitor_FiltersUnmatchedEntry()
    {
        var displays = DisplayIdentityResolver.Resolve(
            new[]
            {
                CreateDisplay("DISPLAY1", true),
                CreateDisplay("DISPLAY2"),
                CreateDisplay("MIRROR_DRIVER")
            },
            new[]
            {
                new DisplayTargetMetadata("DISPLAY1", "device-path-a", "Monitor A"),
                new DisplayTargetMetadata("DISPLAY2", "device-path-b", "Monitor B")
            });

        Assert.Equal(2, displays.Count);
        Assert.DoesNotContain(displays,
            display => display.SystemName == "MIRROR_DRIVER");
    }

    [Fact]
    public void Resolve_DuplicateDeviceIdentityAcrossSources_DowngradesBoth()
    {
        var displays = DisplayIdentityResolver.Resolve(
            new[] { CreateDisplay("DISPLAY1", true), CreateDisplay("DISPLAY2") },
            new[]
            {
                new DisplayTargetMetadata("DISPLAY1", "device-path-a", "Monitor A"),
                new DisplayTargetMetadata("DISPLAY2", "device-path-a", "Monitor A")
            });

        Assert.Equal(2, displays.Count);
        Assert.NotEqual(displays[0].Id, displays[1].Id);
        Assert.All(displays, display => Assert.False(display.CanPersistIdentity));
    }

    private static DisplayInfo CreateDisplay(string systemName, bool isPrimary = false)
    {
        return new DisplayInfo(
            Id: $"gdi:{systemName}",
            Name: systemName,
            Bounds: new DesktopRectangle(0, 0, 1920, 1080),
            WorkingArea: new DesktopRectangle(0, 0, 1920, 1032),
            IsPrimary: isPrimary)
        {
            SystemName = systemName
        };
    }
}

using LaunchPilot.Core.Enums;
using LaunchPilot.Windows.Displays;
using Xunit.Abstractions;

namespace LaunchPilot.Windows.Tests.Displays;

public sealed class WindowsDisplayServiceTests
{
    private readonly ITestOutputHelper _output;
    private readonly WindowsDisplayService _service = new();

    public WindowsDisplayServiceTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetConnectedDisplaysAsync_ReturnsValidDisplays()
    {
        var displays = await _service.GetConnectedDisplaysAsync();

        _output.WriteLine($"Display count: {displays.Count}");

        foreach (var display in displays)
        {
            var bounds = display.Bounds;
            var workingArea = display.WorkingArea;

            _output.WriteLine("------------------------------");
            _output.WriteLine($"Id: {display.Id}");
            _output.WriteLine($"Name: {display.Name}");
            _output.WriteLine($"System name: {display.SystemName}");
            _output.WriteLine($"Identity kind: {display.IdentityKind}");
            _output.WriteLine($"Can persist identity: {display.CanPersistIdentity}");
            _output.WriteLine($"Primary: {display.IsPrimary}");
            _output.WriteLine(
                $"Bounds: X={bounds.X}, Y={bounds.Y}, " +
                $"Width={bounds.Width}, Height={bounds.Height}");
            _output.WriteLine(
                $"Working area: X={workingArea.X}, Y={workingArea.Y}, " +
                $"Width={workingArea.Width}, Height={workingArea.Height}");
        }

        Assert.NotEmpty(displays);
        Assert.Single(displays.Where(display => display.IsPrimary));

        Assert.Equal(
            displays.Count,
            displays.Select(display => display.Id)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count());

        foreach (var display in displays)
        {
            Assert.False(string.IsNullOrWhiteSpace(display.Id));
            Assert.False(string.IsNullOrWhiteSpace(display.Name));
            Assert.False(string.IsNullOrWhiteSpace(display.SystemName));
            Assert.True(display.Bounds.Width > 0);
            Assert.True(display.Bounds.Height > 0);
            Assert.True(display.WorkingArea.Width > 0);
            Assert.True(display.WorkingArea.Height > 0);

            switch (display.IdentityKind)
            {
                case DisplayIdentityKind.MonitorDevicePath:
                    Assert.StartsWith("monitor:", display.Id);
                    Assert.True(display.CanPersistIdentity);
                    break;

                case DisplayIdentityKind.MirroredDevicePaths:
                    Assert.StartsWith("clone:", display.Id);
                    Assert.True(display.CanPersistIdentity);
                    break;

                case DisplayIdentityKind.Transient:
                    Assert.StartsWith("gdi:", display.Id);
                    Assert.False(display.CanPersistIdentity);
                    break;

                default:
                    throw new InvalidOperationException("Unknown display identity kind.");
            }
        }
    }

    [Fact]
    public async Task GetConnectedDisplaysAsync_CancelledToken_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _service.GetConnectedDisplaysAsync(cancellation.Token));
    }
}
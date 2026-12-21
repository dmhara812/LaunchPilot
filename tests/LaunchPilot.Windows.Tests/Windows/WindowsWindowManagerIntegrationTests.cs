using System.Diagnostics;
using System.Text.Json;
using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models;
using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Windows.Displays;
using LaunchPilot.Windows.Interop;
using LaunchPilot.Windows.Processes;
using LaunchPilot.Windows.Windows;
using Xunit.Abstractions;

namespace LaunchPilot.Windows.Tests.Windows;

public sealed class WindowsWindowManagerIntegrationTests
{
    private readonly ITestOutputHelper _output;

    private readonly WindowsDisplayService _displays = new();

    public WindowsWindowManagerIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ApplyPlacementAsync_CustomBounds_MovesAcrossConnectedDisplays()
    {
        var displays = await _displays.GetConnectedDisplaysAsync();
        Assert.NotEmpty(displays);

        // Only a test fixture is moved, never a user's application.
        await WithProbeAsync("single", async (identity, snapshot) =>
        {
            var window = (nint)Assert.Single(snapshot.ExpectedHandles);
            var manager = new WindowsWindowManager(_displays);

            foreach (var display in displays)
            {
                var area = display.WorkingArea;

                // Keep the rectangle well inside the work area, including
                // on monitors with different DPI or a taskbar offset.
                var width = Math.Min(720, area.Width - 40);
                var height = Math.Min(480, area.Height - 40);

                Assert.True(width >= 300 && height >= 200);

                var bounds = new WindowBounds(20, 20, width, height);

                var result = await manager.ApplyPlacementAsync(
                    CreateRequest(identity, display, WindowLaunchMode.Normal, bounds));

                AssertApplied(result, display);

                var expected = new PlacementRectangle(
                    area.X + 20,
                    area.Y + 20,
                    width,
                    height);

                var actual = ReadNormalRectangle(window, display);

                Assert.True(
                    actual.ApproximatelyEquals(expected),
                    $"Expected {expected}; actual {actual}.");

                _output.WriteLine($"Normal requested: {expected}");
                _output.WriteLine($"Normal observed:  {actual}");
                _output.WriteLine("State: Normal; monitor verified.");
            }
        });
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ApplyPlacementAsync_MaximizedThenNormal_UsesTargetDisplay()
    {
        var displays = await _displays.GetConnectedDisplaysAsync();
        Assert.NotEmpty(displays);

        await WithProbeAsync("single", async (identity, snapshot) =>
        {
            var window = (nint)Assert.Single(snapshot.ExpectedHandles);
            var manager = new WindowsWindowManager(_displays);

            foreach (var display in displays)
            {
                var maximized = await manager.ApplyPlacementAsync(
                    CreateRequest(identity, display, WindowLaunchMode.Maximized));

                AssertApplied(maximized, display);

                WindowPlacementDpiContext.Run(() =>
                {
                    Assert.True(WindowPlacementNativeMethods.IsZoomed(window));
                    Assert.False(WindowPlacementNativeMethods.IsIconic(window));
                    AssertTargetMonitor(window, display);
                    return true;
                });

                _output.WriteLine("State: Maximized; monitor verified.");

                // Also exercise restoration and normal mode without custom bounds.
                var normal = await manager.ApplyPlacementAsync(
                    CreateRequest(identity, display, WindowLaunchMode.Normal));

                AssertApplied(normal, display);

                var actual = ReadNormalRectangle(window, display);
                var area = display.WorkingArea;

                Assert.InRange(
                    Math.Abs((long)actual.X -
                        (area.X + (area.Width - actual.Width) / 2)),
                    0L,
                    2L);

                Assert.InRange(
                    Math.Abs((long)actual.Y -
                        (area.Y + (area.Height - actual.Height) / 2)),
                    0L,
                    2L);

                Assert.True(actual.Width <= area.Width + 2);
                Assert.True(actual.Height <= area.Height + 2);

                _output.WriteLine($"Restored and centered: {actual}");
            }
        });
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ApplyPlacementAsync_MultipleWindows_DoesNotMoveThem()
    {
        var displays = await _displays.GetConnectedDisplaysAsync();
        Assert.NotEmpty(displays);

        await WithProbeAsync("multiple", async (identity, snapshot) =>
        {
            Assert.Equal(2, snapshot.ExpectedHandles.Length);

            var handles = snapshot.ExpectedHandles
                .Select(value => (nint)value)
                .ToArray();

            var before = handles.Select(ReadRectangle).ToArray();

            var manager = new WindowsWindowManager(_displays);

            var result = await manager.ApplyPlacementAsync(
                CreateRequest(
                    identity,
                    displays[0],
                    WindowLaunchMode.Normal));

            Assert.Equal(WindowPlacementStatus.Failed, result.Status);
            Assert.Contains("Multiple", result.Message!);

            var after = handles.Select(ReadRectangle).ToArray();

            Assert.Equal(before, after);
            _output.WriteLine("Ambiguity rejected; both window rectangles unchanged.");
        });
    }

    private static WindowPlacementRequest CreateRequest(
        ProcessIdentity identity,
        DisplayInfo target,
        WindowLaunchMode mode,
        WindowBounds? bounds = null)
    {
        return new WindowPlacementRequest
        {
            Process = identity,
            EffectiveDisplayId = target.Id,
            Mode = mode,
            Bounds = bounds,
            Timeout = TimeSpan.FromSeconds(5)
        };
    }

    private void AssertApplied(
        WindowPlacementResult result,
        DisplayInfo display)
    {
        _output.WriteLine(
            $"Display: {display.Name} | {display.SystemName} | {display.Id}");

        _output.WriteLine(
            $"Working area: X={display.WorkingArea.X}, Y={display.WorkingArea.Y}, " +
            $"W={display.WorkingArea.Width}, H={display.WorkingArea.Height}");

        _output.WriteLine($"Result: {result.Status} | {result.Message}");

        Assert.True(
            result.Status == WindowPlacementStatus.Applied,
            $"Expected Applied; returned {result.Status}: {result.Message}");
    }

    private static PlacementRectangle ReadNormalRectangle(
        nint window,
        DisplayInfo display)
    {
        return WindowPlacementDpiContext.Run(() =>
        {
            Assert.False(WindowPlacementNativeMethods.IsIconic(window));
            Assert.False(WindowPlacementNativeMethods.IsZoomed(window));

            AssertTargetMonitor(window, display);

            Assert.True(
                NativeWindowPlacer.TryReadWindowRectangle(
                    window, out var rectangle));

            return rectangle;
        });
    }

    private static PlacementRectangle ReadRectangle(nint window)
    {
        return WindowPlacementDpiContext.Run(() =>
        {
            Assert.True(NativeWindowPlacer.TryReadWindowRectangle(
                window, out var rectangle));

            return rectangle;
        });
    }

    private static void AssertTargetMonitor(nint window, DisplayInfo display)
    {
        Assert.True(
            NativeWindowPlacer.TryResolveTargetMonitor(display, out var target));

        var actual = WindowPlacementNativeMethods.MonitorFromWindow(
            window, WindowPlacementNativeMethods.MonitorDefaultToNull);

        Assert.Equal(target, actual);
    }

    private async Task WithProbeAsync(
        string mode,
        Func<ProcessIdentity, ProbeWindowSnapshot, Task> exercise)
    {
        var executable = Path.Combine(
            AppContext.BaseDirectory,
            "WindowProbe",
            "LaunchPilot.WindowProbe.exe");

        Assert.True(File.Exists(executable), "The WindowProbe is missing from test output.");

        var root = Path.GetFullPath(Path.Combine(
            Path.GetTempPath(),
            "LaunchPilot Tests",
            $"placement-{Guid.NewGuid():N}"));

        Directory.CreateDirectory(root);

        var readyPath = Path.Combine(root, "ready.signal");
        var showPath = Path.Combine(root, "show.signal");
        var snapshotPath = Path.Combine(root, "windows.json");
        var releasePath = Path.Combine(root, "release.signal");

        Process? verified = null;

        try
        {
            var launcher = new WindowsProcessLauncher();

            var result = await launcher.StartAsync(
                new ProcessLaunchRequest
                {
                    ExecutablePath = executable,
                    WorkingDirectory = root,
                    Arguments = new[]
                    {
                        readyPath,
                        showPath,
                        snapshotPath,
                        releasePath,
                        mode
                    }
                });

            Assert.Equal(ProcessLaunchStatus.Started, result.Status);

            var identity = Assert.IsType<ProcessIdentity>(result.Process);

            var candidate = Process.GetProcessById(identity.ProcessId);

            try
            {
                Assert.Equal(
                    identity.StartTimeUtc.UtcDateTime,
                    candidate.StartTime.ToUniversalTime());

                verified = candidate;
            }
            catch
            {
                candidate.Dispose();
                throw;
            }

            await WaitForFileAsync(readyPath);
            File.WriteAllText(showPath, string.Empty);
            await WaitForFileAsync(snapshotPath);

            var snapshot = JsonSerializer.Deserialize<ProbeWindowSnapshot>(
                await File.ReadAllTextAsync(snapshotPath));

            Assert.NotNull(snapshot);
            Assert.Equal(identity.ProcessId, snapshot.ProcessId);

            _output.WriteLine($"Fixture PID: {identity.ProcessId}");

            await exercise(identity, snapshot);

            // Normal shutdown of our own probe, not an arbitrary process.
            File.WriteAllText(releasePath, string.Empty);

            using var exitTimeout =
                new CancellationTokenSource(TimeSpan.FromSeconds(5));

            await verified.WaitForExitAsync(exitTimeout.Token);

            Assert.Equal(0, verified.ExitCode);
        }
        finally
        {
            try
            {
                if (!File.Exists(releasePath))
                {
                    File.WriteAllText(releasePath, string.Empty);
                }

                if (verified is not null)
                {
                    using var cleanupTimeout =
                        new CancellationTokenSource(TimeSpan.FromSeconds(5));

                    await verified.WaitForExitAsync(cleanupTimeout.Token);
                    Directory.Delete(root, recursive: true);
                }
                else
                {
                    _output.WriteLine($"Temporary fixture retained: {root}");
                }
            }
            catch (Exception exception) when (
                exception is IOException or
                UnauthorizedAccessException or
                InvalidOperationException or
                OperationCanceledException)
            {
                _output.WriteLine($"Fixture cleanup incomplete: {exception.GetType().Name}");
                _output.WriteLine($"Temporary fixture retained: {root}");
            }
            finally
            {
                verified?.Dispose();
            }
        }
    }

    private static async Task WaitForFileAsync(string path)
    {
        var timer = Stopwatch.StartNew();

        while (!File.Exists(path) &&
               timer.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(50);
        }

        Assert.True(
            File.Exists(path),
            $"The probe did not publish {Path.GetFileName(path)}.");
    }

    private sealed record ProbeWindowSnapshot(
        int ProcessId,
        long[] ExpectedHandles,
        long[] ExcludedHandles);
}

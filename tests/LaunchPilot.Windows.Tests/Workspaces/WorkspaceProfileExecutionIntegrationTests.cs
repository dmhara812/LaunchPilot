using System.Diagnostics;
using System.Text.Json;
using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models;
using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Core.Services;
using LaunchPilot.Windows.Displays;
using LaunchPilot.Windows.Interop;
using LaunchPilot.Windows.Processes;
using LaunchPilot.Windows.Windows;
using Xunit.Abstractions;

namespace LaunchPilot.Windows.Tests.Workspaces;

public sealed class WorkspaceProfileExecutionIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public WorkspaceProfileExecutionIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ExecuteAsync_MixedWorkspace_LaunchesAndPlacesEnabledItems()
    {
        var displays = new WindowsDisplayService();

        var connected = await displays.GetConnectedDisplaysAsync();
        Assert.NotEmpty(connected);

        var target = connected.FirstOrDefault(display => !display.IsPrimary)
            ?? connected[0];

        await using var fixtures = new ProbeFixtures(_output);

        var area = target.WorkingArea;
        var width = Math.Min(720, area.Width - 40);
        var height = Math.Min(480, area.Height - 40);

        Assert.True(width >= 300 && height >= 200);

        var windowApp = fixtures.WindowApp(new WindowPlacement
        {
            TargetDisplayId = target.Id,
            Mode = WindowLaunchMode.Normal,
            Bounds = new WindowBounds(20, 20, width, height)
        });

        var missingId = $"monitor:missing-{Guid.NewGuid():N}";

        var processApp = fixtures.ProcessApp() with
        {
            Placement = new WindowPlacement
            {
                TargetDisplayId = missingId,
                OnMissingDisplay = MissingDisplayBehavior.SkipPlacement
            }
        };

        // Even if accidentally executed, the disabled entry references only
        // the same controlled test executable, never a user's application.
        var disabledApp = fixtures.ProcessApp() with
        {
            Name = "Disabled probe",
            IsEnabled = false
        };

        var profile = CreateProfile(windowApp, processApp, disabledApp);

        var executor = CreateExecutor(displays);

        var result = await executor.ExecuteAsync(profile);

        // Track identities before assertions so failure cleanup can release
        // and wait for our own fixture processes.
        fixtures.Track(result);

        WriteResult(result);

        Assert.Equal(WorkspaceExecutionStatus.CompletedWithIssues, result.Status);
        Assert.Equal(3, result.Applications.Count);
        Assert.Empty(result.ValidationErrors);

        var windowItem = result.Applications[0];

        Assert.Equal(windowApp.Id, windowItem.ApplicationId);
        Assert.Equal(ApplicationExecutionStatus.PlacementApplied, windowItem.Status);
        Assert.Equal(WindowPlacementStatus.Applied, windowItem.Placement?.Status);
        Assert.Equal(target.Id, windowItem.RequestedDisplayId);
        Assert.Equal(target.Id, windowItem.EffectiveDisplayId);

        var windowIdentity = Assert.IsType<ProcessIdentity>(windowItem.Launch?.Process);

        var windowSnapshot = await fixtures.ReadWindowSnapshotAsync();
        Assert.Equal(windowIdentity.ProcessId, windowSnapshot.ProcessId);

        var hwnd = (nint)Assert.Single(windowSnapshot.ExpectedHandles);

        WindowPlacementDpiContext.Run(() =>
        {
            Assert.False(WindowPlacementNativeMethods.IsZoomed(hwnd));
            Assert.False(WindowPlacementNativeMethods.IsIconic(hwnd));

            AssertTargetMonitor(hwnd, target);

            Assert.True(NativeWindowPlacer.TryReadWindowRectangle(hwnd, out var rect));

            var expected = new PlacementRectangle(
                area.X + 20,
                area.Y + 20,
                width,
                height);

            Assert.True(rect.ApproximatelyEquals(expected));

            _output.WriteLine($"Normal window verified: {rect}");

            return true;
        });

        var processItem = result.Applications[1];

        Assert.Equal(processApp.Id, processItem.ApplicationId);
        Assert.Equal(ApplicationExecutionStatus.PlacementSkipped, processItem.Status);
        Assert.Equal(missingId, processItem.RequestedDisplayId);
        Assert.Null(processItem.EffectiveDisplayId);
        Assert.Null(processItem.Placement);

        var processIdentity = Assert.IsType<ProcessIdentity>(processItem.Launch?.Process);

        var processSnapshot = await fixtures.ReadProcessSnapshotAsync();

        Assert.Equal(processIdentity.ProcessId, processSnapshot.ProcessId);
        Assert.Equal(new[] { "LP007", "café 日本語", "" }, processSnapshot.Arguments);

        Assert.Equal(ApplicationExecutionStatus.Disabled, result.Applications[2].Status);
        Assert.Null(result.Applications[2].Launch);

        await fixtures.ReleaseAndVerifyAsync();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ExecuteAsync_MissingDisplayFallback_MaximizesOnPrimary()
    {
        var displays = new WindowsDisplayService();

        var connected = await displays.GetConnectedDisplaysAsync();

        var primary = Assert.Single(connected, display => display.IsPrimary);

        await using var fixtures = new ProbeFixtures(_output);

        var missingId = $"monitor:missing-{Guid.NewGuid():N}";

        var app = fixtures.WindowApp(new WindowPlacement
        {
            TargetDisplayId = missingId,
            Mode = WindowLaunchMode.Maximized,
            OnMissingDisplay = MissingDisplayBehavior.UsePrimaryDisplay
        });

        var profile = CreateProfile(app);

        var executor = CreateExecutor(displays);

        var result = await executor.ExecuteAsync(profile);

        fixtures.Track(result);

        WriteResult(result);

        Assert.Equal(WorkspaceExecutionStatus.Completed, result.Status);

        var item = Assert.Single(result.Applications);

        Assert.Equal(ApplicationExecutionStatus.PlacementApplied, item.Status);
        Assert.Equal(missingId, item.RequestedDisplayId);
        Assert.Equal(primary.Id, item.EffectiveDisplayId);
        Assert.Equal(missingId, app.Placement!.TargetDisplayId);

        var identity = Assert.IsType<ProcessIdentity>(item.Launch?.Process);

        var snapshot = await fixtures.ReadWindowSnapshotAsync();

        Assert.Equal(identity.ProcessId, snapshot.ProcessId);

        var hwnd = (nint)Assert.Single(snapshot.ExpectedHandles);

        WindowPlacementDpiContext.Run(() =>
        {
            Assert.True(WindowPlacementNativeMethods.IsZoomed(hwnd));
            Assert.False(WindowPlacementNativeMethods.IsIconic(hwnd));
            AssertTargetMonitor(hwnd, primary);
            return true;
        });

        _output.WriteLine("Primary fallback and maximized state verified.");

        await fixtures.ReleaseAndVerifyAsync();
    }

    private static WorkspaceProfile CreateProfile(params ApplicationLaunchItem[] apps) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = "Integration workspace",
            Applications = apps
        };

    private static WorkspaceProfileExecutor CreateExecutor(
        WindowsDisplayService displays)
    {
        return new WorkspaceProfileExecutor(
            displays,
            new WindowsProcessLauncher(),
            new WindowsWindowManager(displays),
            TimeSpan.FromSeconds(10));
    }

    private static void AssertTargetMonitor(
        nint hwnd,
        DisplayInfo display)
    {
        Assert.True(
            NativeWindowPlacer.TryResolveTargetMonitor(display, out var expected));

        Assert.Equal(
            expected,
            WindowPlacementNativeMethods.MonitorFromWindow(
                hwnd, WindowPlacementNativeMethods.MonitorDefaultToNull));
    }

    private void WriteResult(WorkspaceExecutionResult result)
    {
        _output.WriteLine($"Workspace status: {result.Status}");

        foreach (var item in result.Applications)
        {
            _output.WriteLine(
                $"{item.ApplicationName}: {item.Status} | " +
                $"Launch={item.Launch?.Status} | Placement={item.Placement?.Status}");

            _output.WriteLine($"Requested={item.RequestedDisplayId}");
            _output.WriteLine($"Effective={item.EffectiveDisplayId}");

            if (item.Message is not null)
            {
                _output.WriteLine(item.Message);
            }
        }
    }

    private sealed class ProbeFixtures : IAsyncDisposable
    {
        private readonly ITestOutputHelper _output;
        private readonly string _root;

        private readonly string _readyPath;
        private readonly string _showPath;
        private readonly string _windowSnapshot;
        private readonly string _windowRelease;

        private readonly string _processSnapshot;
        private readonly string _processRelease;

        private readonly List<Process> _verified = new();
        private bool _allTracked;
        private bool _exitVerified;

        public ProbeFixtures(ITestOutputHelper output)
        {
            _output = output;

            _root = Path.GetFullPath(Path.Combine(
                Path.GetTempPath(),
                "LaunchPilot Tests",
                $"workspace-{Guid.NewGuid():N}"));

            Directory.CreateDirectory(_root);

            _readyPath = Path.Combine(_root, "ready.signal");
            _showPath = Path.Combine(_root, "show.signal");
            _windowSnapshot = Path.Combine(_root, "windows.json");
            _windowRelease = Path.Combine(_root, "window-release.signal");

            _processSnapshot = Path.Combine(_root, "process.json");
            _processRelease = Path.Combine(_root, "process-release.signal");

            // Allow the WPF probe to show its window as soon as its own
            // initialization completes. The real locator still awaits it.
            File.WriteAllText(_showPath, string.Empty);
        }

        public ApplicationLaunchItem WindowApp(WindowPlacement placement)
        {
            var executable = Path.Combine(
                AppContext.BaseDirectory,
                "WindowProbe",
                "LaunchPilot.WindowProbe.exe");

            Assert.True(File.Exists(executable), "WindowProbe was not copied.");

            return new ApplicationLaunchItem
            {
                Id = Guid.NewGuid(),
                Name = "Window probe",
                ExecutablePath = executable,
                WorkingDirectory = _root,
                Arguments = new[]
                {
                    _readyPath,
                    _showPath,
                    _windowSnapshot,
                    _windowRelease,
                    "single"
                },
                Placement = placement
            };
        }

        public ApplicationLaunchItem ProcessApp()
        {
            var executable = Path.Combine(
                AppContext.BaseDirectory,
                "ProcessProbe",
                "LaunchPilot.ProcessProbe.exe");

            Assert.True(File.Exists(executable), "ProcessProbe was not copied.");

            return new ApplicationLaunchItem
            {
                Id = Guid.NewGuid(),
                Name = "Process probe",
                ExecutablePath = executable,
                WorkingDirectory = _root,
                Arguments = new[]
                {
                    _processSnapshot,
                    _processRelease,
                    "LP007",
                    "café 日本語",
                    ""
                }
            };
        }

        public void Track(WorkspaceExecutionResult result)
        {
            // Only keep handles for confirmed fixture identities. Do not
            // resolve or terminate a process by PID alone.
            var allTracked = result.Status is
                WorkspaceExecutionStatus.Completed or
                WorkspaceExecutionStatus.CompletedWithIssues;

            foreach (var item in result.Applications)
            {
                if (item.Status == ApplicationExecutionStatus.Disabled)
                {
                    continue;
                }

                var launch = item.Launch;

                if (launch is null ||
                    launch.Status != ProcessLaunchStatus.Started ||
                    launch.Process is not { } identity)
                {
                    allTracked = false;
                    continue;
                }

                // A duplicate identity is not a second fixture process.
                if (_verified.Any(process => process.Id == identity.ProcessId))
                {
                    allTracked = false;
                    continue;
                }

                var process = Process.GetProcessById(identity.ProcessId);

                try
                {
                    // Open and retain the native process handle before requesting
                    // shutdown, allowing the exit code to be retrieved reliably.
                    var handle = process.SafeHandle;

                    Assert.False(handle.IsInvalid);
                    Assert.False(handle.IsClosed);

                    Assert.Equal(
                        identity.StartTimeUtc.UtcDateTime,
                        process.StartTime.ToUniversalTime());

                    Assert.False(process.HasExited);

                    _verified.Add(process);
                }
                catch
                {
                    process.Dispose();
                    throw;
                }
            }

            _allTracked = allTracked &&
                _verified.Count == result.Applications.Count(item =>
                    item.Status != ApplicationExecutionStatus.Disabled);
        }

        public Task<ProbeWindowSnapshot> ReadWindowSnapshotAsync() =>
            ReadJsonAsync<ProbeWindowSnapshot>(_windowSnapshot);

        public Task<ProbeProcessSnapshot> ReadProcessSnapshotAsync() =>
            ReadJsonAsync<ProbeProcessSnapshot>(_processSnapshot);

        public async Task ReleaseAndVerifyAsync()
        {
            Assert.True(_allTracked, "Not all launched fixture identities were confirmed.");

            SignalRelease();

            foreach (var process in _verified)
            {
                using var timeout =
                    new CancellationTokenSource(TimeSpan.FromSeconds(5));

                await process.WaitForExitAsync(timeout.Token);
                Assert.Equal(0, process.ExitCode);
            }

            _exitVerified = true;
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                // Release both fixtures even when execution failed or a
                // process identity could not be captured.
                SignalRelease();

                foreach (var process in _verified)
                {
                    using var timeout =
                        new CancellationTokenSource(TimeSpan.FromSeconds(5));

                    await process.WaitForExitAsync(timeout.Token);
                }

                if (_allTracked && _exitVerified)
                {
                    Directory.Delete(_root, recursive: true);
                }
                else
                {
                    // Keep the release markers for unconfirmed fixtures.
                    _output.WriteLine($"Temporary fixture retained: {_root}");
                }
            }
            catch (Exception exception) when (
                exception is IOException or
                UnauthorizedAccessException or
                InvalidOperationException or
                OperationCanceledException)
            {
                _output.WriteLine($"Fixture cleanup incomplete: {exception.GetType().Name}");
                _output.WriteLine($"Temporary fixture retained: {_root}");
            }
            finally
            {
                foreach (var process in _verified)
                {
                    process.Dispose();
                }
            }
        }

        private void SignalRelease()
        {
            if (!File.Exists(_windowRelease))
            {
                File.WriteAllText(_windowRelease, string.Empty);
            }

            if (!File.Exists(_processRelease))
            {
                File.WriteAllText(_processRelease, string.Empty);
            }
        }

        private static async Task<T> ReadJsonAsync<T>(string path)
            where T : class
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

            var value = JsonSerializer.Deserialize<T>(
                await File.ReadAllTextAsync(path));

            Assert.NotNull(value);
            return value;
        }
    }

    private sealed record ProbeWindowSnapshot(
        int ProcessId,
        long[] ExpectedHandles,
        long[] ExcludedHandles);

    private sealed record ProbeProcessSnapshot(
        int ProcessId,
        string WorkingDirectory,
        string[] Arguments);
}

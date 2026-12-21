using System.Diagnostics;
using System.Text.Json;
using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Windows.Processes;
using LaunchPilot.Windows.Windows;
using Xunit.Abstractions;

namespace LaunchPilot.Windows.Tests.Windows;

public sealed class WindowsWindowLocatorIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public WindowsWindowLocatorIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task WaitForWindowsAsync_DelayedWindow_FindsEligibleWindow()
    {
        await WithProbeAsync("single", async fixture =>
        {
            var locator = new WindowsWindowLocator();

            // The process exists, including an invisible HWND, but there
            // is no eligible top-level window yet.
            var beforeShow = await locator.WaitForWindowsAsync(
                fixture.Identity,
                TimeSpan.Zero);

            Assert.Equal(WindowLookupStatus.TimedOut, beforeShow.Status);
            Assert.Empty(beforeShow.Handles);

            var lookup = locator.WaitForWindowsAsync(
                fixture.Identity,
                TimeSpan.FromSeconds(10));

            File.WriteAllText(fixture.ShowPath, string.Empty);

            var result = await lookup;
            var snapshot = await ReadSnapshotAsync(fixture.SnapshotPath);

            Assert.Single(snapshot.ExpectedHandles);
            AssertMatches(result, fixture.Identity, snapshot);

            // Read again after the probe published all auxiliary windows.
            var complete = await locator.WaitForWindowsAsync(
                fixture.Identity,
                TimeSpan.FromSeconds(3));

            AssertMatches(complete, fixture.Identity, snapshot);
        });
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task WaitForWindowsAsync_MultipleWindows_ReturnsAllCandidates()
    {
        await WithProbeAsync("multiple", async fixture =>
        {
            File.WriteAllText(fixture.ShowPath, string.Empty);

            var snapshot = await ReadSnapshotAsync(fixture.SnapshotPath);

            // Both independent windows have already been shown.
            Assert.Equal(2, snapshot.ExpectedHandles.Length);

            var locator = new WindowsWindowLocator();

            var result = await locator.WaitForWindowsAsync(
                fixture.Identity,
                TimeSpan.FromSeconds(3));

            AssertMatches(result, fixture.Identity, snapshot);
        });
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task WaitForWindowsAsync_MismatchedIdentity_RejectsProcess()
    {
        // Reuse a known living PID but deliberately provide the wrong
        // creation time. No real application is targeted or changed.
        using var current = Process.GetCurrentProcess();

        var identity = new ProcessIdentity(
            current.Id,
            new DateTimeOffset(current.StartTime.ToUniversalTime())
                .AddMinutes(-1));

        var locator = new WindowsWindowLocator();

        var result = await locator.WaitForWindowsAsync(
            identity,
            TimeSpan.FromSeconds(3));

        Assert.Equal(WindowLookupStatus.ProcessUnavailable, result.Status);
        Assert.Empty(result.Handles);

        _output.WriteLine("Mismatched process identity correctly rejected.");
    }

    private async Task WithProbeAsync(
        string mode,
        Func<ProbeFixture, Task> exercise)
    {
        var executablePath = Path.Combine(
            AppContext.BaseDirectory,
            "WindowProbe",
            "LaunchPilot.WindowProbe.exe");

        Assert.True(
            File.Exists(executablePath),
            "The window probe was not copied to the test output directory.");

        var root = Path.GetFullPath(Path.Combine(
            Path.GetTempPath(),
            "LaunchPilot Tests",
            $"window-{Guid.NewGuid():N}"));

        Directory.CreateDirectory(root);

        var readyPath = Path.Combine(root, "ready.signal");
        var showPath = Path.Combine(root, "show.signal");
        var snapshotPath = Path.Combine(root, "windows.json");
        var releasePath = Path.Combine(root, "release.signal");

        Process? verifiedProcess = null;

        try
        {
            var launcher = new WindowsProcessLauncher();

            var request = new ProcessLaunchRequest
            {
                ExecutablePath = executablePath,
                WorkingDirectory = root,
                Arguments = new[]
                {
                    readyPath,
                    showPath,
                    snapshotPath,
                    releasePath,
                    mode
                }
            };

            var launch = await launcher.StartAsync(request);

            _output.WriteLine($"Probe launch status: {launch.Status}");

            Assert.Equal(ProcessLaunchStatus.Started, launch.Status);

            var identity = Assert.IsType<ProcessIdentity>(launch.Process);

            var candidate = Process.GetProcessById(identity.ProcessId);

            try
            {
                Assert.Equal(
                    identity.StartTimeUtc.UtcDateTime,
                    candidate.StartTime.ToUniversalTime());

                verifiedProcess = candidate;
            }
            catch
            {
                candidate.Dispose();
                throw;
            }

            await WaitForFileAsync(readyPath);

            var fixture = new ProbeFixture(
                identity,
                showPath,
                snapshotPath);

            await exercise(fixture);

            // A successful test also confirms normal process shutdown.
            File.WriteAllText(releasePath, string.Empty);

            using var exitTimeout =
                new CancellationTokenSource(TimeSpan.FromSeconds(5));

            await verifiedProcess.WaitForExitAsync(exitTimeout.Token);
            Assert.Equal(0, verifiedProcess.ExitCode);
        }
        finally
        {
            try
            {
                if (!File.Exists(releasePath))
                {
                    File.WriteAllText(releasePath, string.Empty);
                }

                if (verifiedProcess is not null)
                {
                    using var cleanupTimeout =
                        new CancellationTokenSource(TimeSpan.FromSeconds(5));

                    await verifiedProcess.WaitForExitAsync(cleanupTimeout.Token);
                    Directory.Delete(root, recursive: true);
                }
                else
                {
                    // Keep the release marker if startup or ownership could
                    // not be confirmed. The fixture also has its own timeout.
                    _output.WriteLine($"Temporary fixture retained: {root}");
                }
            }
            catch (Exception exception) when (
                exception is IOException or
                UnauthorizedAccessException or
                InvalidOperationException or
                OperationCanceledException)
            {
                _output.WriteLine(
                    $"Fixture cleanup incomplete: {exception.GetType().Name}");
                _output.WriteLine($"Temporary fixture retained: {root}");
            }
            finally
            {
                verifiedProcess?.Dispose();
            }
        }
    }

    private static async Task WaitForFileAsync(string path)
    {
        var timer = Stopwatch.StartNew();

        while (!File.Exists(path) && timer.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(50);
        }

        Assert.True(File.Exists(path), $"Probe did not publish {Path.GetFileName(path)}.");
    }

    private static async Task<ProbeWindowSnapshot> ReadSnapshotAsync(
        string snapshotPath)
    {
        await WaitForFileAsync(snapshotPath);

        var snapshot = JsonSerializer.Deserialize<ProbeWindowSnapshot>(
            await File.ReadAllTextAsync(snapshotPath));

        Assert.NotNull(snapshot);
        return snapshot;
    }

    private void AssertMatches(
        WindowLookupResult result,
        ProcessIdentity identity,
        ProbeWindowSnapshot snapshot)
    {
        Assert.Equal(WindowLookupStatus.Found, result.Status);
        Assert.Equal(identity.ProcessId, snapshot.ProcessId);

        var actual = result.Handles
            .Select(handle => handle.ToInt64())
            .OrderBy(handle => handle)
            .ToArray();

        Assert.Equal(
            snapshot.ExpectedHandles.OrderBy(handle => handle).ToArray(),
            actual);

        Assert.Equal(2, snapshot.ExcludedHandles.Length);

        foreach (var excluded in snapshot.ExcludedHandles)
        {
            Assert.DoesNotContain(excluded, actual);
        }

        _output.WriteLine($"PID: {identity.ProcessId}");
        _output.WriteLine($"Status: {result.Status}");
        _output.WriteLine($"Eligible windows: {actual.Length}");
        _output.WriteLine($"Excluded fixture windows: {snapshot.ExcludedHandles.Length}");

        foreach (var handle in actual)
        {
            _output.WriteLine($"HWND: 0x{handle:X}");
        }
    }

    private sealed record ProbeFixture(
        ProcessIdentity Identity,
        string ShowPath,
        string SnapshotPath);

    private sealed record ProbeWindowSnapshot(
        int ProcessId,
        long[] ExpectedHandles,
        long[] ExcludedHandles);
}

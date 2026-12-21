using System.Diagnostics;
using System.Text.Json;
using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Windows.Processes;
using Xunit.Abstractions;

namespace LaunchPilot.Windows.Tests.Processes;

public sealed class WindowsProcessLauncherIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public WindowsProcessLauncherIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task StartAsync_Probe_ReturnsIdentityAndPreservesLaunchConfiguration()
    {
        var executablePath = Path.Combine(
            AppContext.BaseDirectory,
            "ProcessProbe",
            "LaunchPilot.ProcessProbe.exe");

        Assert.True(
            File.Exists(executablePath),
            "The process probe was not copied to the test output directory.");

        var root = Path.GetFullPath(Path.Combine(
            Path.GetTempPath(),
            "LaunchPilot Tests",
            $"processo-{Guid.NewGuid():N}"));

        var workingDirectory = Path.Combine(root, "working folder");
        Directory.CreateDirectory(workingDirectory);

        var resultPath = Path.Combine(root, "result.json");
        var releasePath = Path.Combine(root, "release.signal");

        string[] expectedArguments =
        [
            "",
            "hello world",
            "café 日本語",
            "quoted \"text\"",
            "trailing\\",
            "&"
        ];

        var request = new ProcessLaunchRequest
        {
            ExecutablePath = executablePath,
            WorkingDirectory = workingDirectory,
            Arguments = new[] { resultPath, releasePath }
                .Concat(expectedArguments)
                .ToArray()
        };

        Process? probe = null;
        var launchAttempted = false;
        var canDeleteDirectory = true;

        try
        {
            var launcher = new WindowsProcessLauncher();

            launchAttempted = true;
            canDeleteDirectory = false;

            var result = await launcher.StartAsync(request);

            if (result.Status == ProcessLaunchStatus.Failed)
            {
                // Report the failure without assuming no process exists.
                _output.WriteLine($"Startup failure: {result.Message}");
            }

            Assert.Equal(ProcessLaunchStatus.Started, result.Status);
            var identity = Assert.IsType<ProcessIdentity>(result.Process);

            // Verify creation time as well as PID; Windows can reuse PIDs.
            var candidate = Process.GetProcessById(identity.ProcessId);

            try
            {
                Assert.Equal(
                    identity.StartTimeUtc.UtcDateTime,
                    candidate.StartTime.ToUniversalTime());

                probe = candidate;
            }
            catch
            {
                candidate.Dispose();
                throw;
            }

            var timer = Stopwatch.StartNew();

            while (!File.Exists(resultPath) &&
                   timer.Elapsed < TimeSpan.FromSeconds(10))
            {
                await Task.Delay(50);
            }

            Assert.True(
                File.Exists(resultPath),
                "The process probe did not publish a result in time.");

            var payload = JsonSerializer.Deserialize<ProbePayload>(
                await File.ReadAllTextAsync(resultPath));

            Assert.NotNull(payload);
            Assert.Equal(identity.ProcessId, payload.ProcessId);
            Assert.Equal(expectedArguments, payload.Arguments);

            Assert.True(
                string.Equals(
                    workingDirectory,
                    Path.GetFullPath(payload.WorkingDirectory),
                    StringComparison.OrdinalIgnoreCase),
                "The working directory was not passed correctly.");

            _output.WriteLine($"Status: {result.Status}");
            _output.WriteLine($"PID: {identity.ProcessId}");
            _output.WriteLine($"Start time UTC: {identity.StartTimeUtc:O}");
            _output.WriteLine("Working directory verified: True");
            _output.WriteLine($"Arguments verified: {payload.Arguments.Length}");

            // A normal successful test also verifies graceful fixture exit.
            File.WriteAllText(releasePath, string.Empty);
            using var exitTimeout =
                new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await probe.WaitForExitAsync(exitTimeout.Token);
            Assert.Equal(0, probe.ExitCode);
        }
        finally
        {
            try
            {
                // Release only our own test fixture. Do not kill arbitrary
                // processes, even if an assertion or identity check failed.
                if (launchAttempted && !File.Exists(releasePath))
                {
                    File.WriteAllText(releasePath, string.Empty);
                }

                if (probe is not null)
                {
                    using var timeout =
                        new CancellationTokenSource(TimeSpan.FromSeconds(5));

                    await probe.WaitForExitAsync(timeout.Token);
                    canDeleteDirectory = true;
                }

                if (canDeleteDirectory)
                {
                    Directory.Delete(root, recursive: true);
                }
                else
                {
                    // If startup cannot be confirmed, leave the signal and
                    // allow the probe to exit by itself.
                    _output.WriteLine($"Temporary fixture retained: {root}");
                }
            }
            catch (Exception exception) when (
                exception is IOException or
                UnauthorizedAccessException or
                OperationCanceledException or
                InvalidOperationException)
            {
                _output.WriteLine(
                    $"Fixture cleanup incomplete: {exception.GetType().Name}");
                _output.WriteLine($"Temporary fixture retained: {root}");
            }
            finally
            {
                probe?.Dispose();
            }
        }
    }

    private sealed record ProbePayload(
        int ProcessId,
        string WorkingDirectory,
        string[] Arguments);
}
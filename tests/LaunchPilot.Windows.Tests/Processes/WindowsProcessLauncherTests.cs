using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Windows.Processes;

namespace LaunchPilot.Windows.Tests.Processes;

public sealed class WindowsProcessLauncherTests
{
    [Fact]
    public async Task StartAsync_InvalidPath_ReturnsFailed()
    {
        var launcher = new WindowsProcessLauncher();

        var request = new ProcessLaunchRequest
        {
            ExecutablePath = "relative.exe"
        };

        var result = await launcher.StartAsync(request);

        Assert.Equal(ProcessLaunchStatus.Failed, result.Status);
        Assert.Null(result.Process);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public async Task StartAsync_PreCancelledToken_ThrowsCancellation()
    {
        var launcher = new WindowsProcessLauncher();

        var request = new ProcessLaunchRequest
        {
            ExecutablePath = "relative.exe"
        };

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => launcher.StartAsync(request, cancellation.Token));
    }
}
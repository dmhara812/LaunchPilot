using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models.Runtime;

namespace LaunchPilot.Core.Tests.Models.Runtime;

public sealed class ProcessLaunchResultTests
{
    [Fact]
    public void Started_ValidProcess_ReturnsStartedResult()
    {
        var process = new ProcessIdentity(
            1234,
            DateTimeOffset.UtcNow);

        var result = ProcessLaunchResult.Started(process);

        Assert.Equal(
            ProcessLaunchStatus.Started,
            result.Status);

        Assert.Equal(process, result.Process);
        Assert.Null(result.Message);
    }

    [Fact]
    public void StartedWithoutIdentity_ReturnsNoProcess()
    {
        var result = ProcessLaunchResult
            .StartedWithoutIdentity(
                "Process identity is unavailable.");

        Assert.Equal(
            ProcessLaunchStatus.StartedWithoutIdentity,
            result.Status);

        Assert.Null(result.Process);
    }

    [Fact]
    public void Failed_ReturnsFailureResult()
    {
        var result = ProcessLaunchResult.Failed(
            "Executable was not found.");

        Assert.Equal(
            ProcessLaunchStatus.Failed,
            result.Status);

        Assert.Null(result.Process);

        Assert.Equal(
            "Executable was not found.",
            result.Message);
    }

    [Fact]
    public void Failed_EmptyMessage_ThrowsException()
    {
        Assert.Throws<ArgumentException>(
            () => ProcessLaunchResult.Failed(string.Empty));
    }
}
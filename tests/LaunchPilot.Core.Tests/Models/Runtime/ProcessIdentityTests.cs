using LaunchPilot.Core.Models.Runtime;

namespace LaunchPilot.Core.Tests.Models.Runtime;

public sealed class ProcessIdentityTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_InvalidProcessId_ThrowsException(
        int processId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ProcessIdentity(
                processId,
                DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Constructor_StartTime_NormalizesToUtc()
    {
        var startTime = new DateTimeOffset(
            2026,
            12,
            21,
            10,
            0,
            0,
            TimeSpan.FromHours(-3));

        var identity = new ProcessIdentity(
            1234,
            startTime);

        Assert.Equal(1234, identity.ProcessId);

        Assert.Equal(
            TimeSpan.Zero,
            identity.StartTimeUtc.Offset);

        Assert.Equal(
            startTime.ToUniversalTime(),
            identity.StartTimeUtc);
    }
}
using LaunchPilot.Windows.Windows;

namespace LaunchPilot.Windows.Tests.Windows;

public sealed class WindowCandidateTests
{
    [Theory]
    // HWND, PID, visible, owner, tool, cloaked, expected
    [InlineData(1, 42, true, false, false, false, true)]
    [InlineData(0, 42, true, false, false, false, false)]
    [InlineData(1, 99, true, false, false, false, false)]
    [InlineData(1, 42, false, false, false, false, false)]
    [InlineData(1, 42, true, true, false, false, false)]
    [InlineData(1, 42, true, false, true, false, false)]
    [InlineData(1, 42, true, false, false, true, false)]
    public void IsEligibleFor_AppliesWindowPolicy(
        int handle,
        int processId,
        bool visible,
        bool owner,
        bool tool,
        bool cloaked,
        bool expected)
    {
        var candidate = new WindowCandidate(
            (nint)handle,
            (uint)processId,
            visible,
            owner,
            tool,
            cloaked);

        Assert.Equal(expected, candidate.IsEligibleFor(42));
    }
}
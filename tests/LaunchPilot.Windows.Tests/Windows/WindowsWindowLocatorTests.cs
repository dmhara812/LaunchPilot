using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Windows.Windows;

namespace LaunchPilot.Windows.Tests.Windows;

public sealed class WindowsWindowLocatorTests
{
    private static readonly ProcessIdentity Identity =
        new(42, DateTimeOffset.UtcNow);

    private static readonly TimeSpan PollInterval =
        TimeSpan.FromMilliseconds(10);

    [Fact]
    public async Task WaitForWindowsAsync_FoundImmediately_ReturnsAllHandles()
    {
        var locator = new WindowsWindowLocator(
            _ => WindowLookupResult.Found(new nint[] { 20, 10, 20, 0 }),
            PollInterval);

        var result = await locator.WaitForWindowsAsync(
            Identity,
            TimeSpan.Zero);

        Assert.Equal(WindowLookupStatus.Found, result.Status);
        Assert.Equal(new nint[] { 10, 20 }, result.Handles.ToArray());
    }

    [Fact]
    public async Task WaitForWindowsAsync_WindowAppearsLater_Retries()
    {
        var calls = 0;

        var locator = new WindowsWindowLocator(
            _ => ++calls == 1
                ? WindowLookupResult.Empty(WindowLookupStatus.NoWindow)
                : WindowLookupResult.Found(new nint[] { 10 }),
            PollInterval);

        var result = await locator.WaitForWindowsAsync(
            Identity,
            TimeSpan.FromSeconds(3));

        Assert.Equal(WindowLookupStatus.Found, result.Status);
        Assert.Equal(2, calls);
        Assert.Equal((nint)10, Assert.Single(result.Handles));
    }

    [Fact]
    public async Task WaitForWindowsAsync_ZeroTimeout_PerformsSingleScan()
    {
        var calls = 0;

        var locator = new WindowsWindowLocator(
            _ =>
            {
                calls++;
                return WindowLookupResult.Empty(WindowLookupStatus.NoWindow);
            },
            PollInterval);

        var result = await locator.WaitForWindowsAsync(
            Identity,
            TimeSpan.Zero);

        Assert.Equal(WindowLookupStatus.TimedOut, result.Status);
        Assert.Empty(result.Handles);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task WaitForWindowsAsync_NoWindowUntilDeadline_ReturnsTimedOut()
    {
        var locator = new WindowsWindowLocator(
            _ => WindowLookupResult.Empty(WindowLookupStatus.NoWindow),
            PollInterval);

        var result = await locator.WaitForWindowsAsync(
            Identity,
            TimeSpan.FromMilliseconds(80));

        Assert.Equal(WindowLookupStatus.TimedOut, result.Status);
        Assert.Empty(result.Handles);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WaitForWindowsAsync_TerminalStatus_DoesNotRetry(
        bool processUnavailable)
    {
        var status = processUnavailable
            ? WindowLookupStatus.ProcessUnavailable
            : WindowLookupStatus.NativeFailure;
        var calls = 0;

        var locator = new WindowsWindowLocator(
            _ =>
            {
                calls++;
                return WindowLookupResult.Empty(status);
            },
            PollInterval);

        var result = await locator.WaitForWindowsAsync(
            Identity,
            TimeSpan.FromSeconds(3));

        Assert.Equal(status, result.Status);
        Assert.Empty(result.Handles);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task WaitForWindowsAsync_PreCancelled_DoesNotScan()
    {
        var locator = new WindowsWindowLocator(
            _ => throw new InvalidOperationException("Unexpected scan."),
            PollInterval);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => locator.WaitForWindowsAsync(
                Identity,
                TimeSpan.FromSeconds(3),
                cancellation.Token));
    }

    [Fact]
    public async Task WaitForWindowsAsync_CancelledDuringWait_ThrowsCancellation()
    {
        var scanStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var locator = new WindowsWindowLocator(
            _ =>
            {
                scanStarted.TrySetResult(true);
                return WindowLookupResult.Empty(WindowLookupStatus.NoWindow);
            },
            PollInterval);

        using var cancellation = new CancellationTokenSource();

        var lookup = locator.WaitForWindowsAsync(
            Identity,
            TimeSpan.FromSeconds(10),
            cancellation.Token);

        try
        {
            await scanStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            cancellation.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => lookup);
    }
}

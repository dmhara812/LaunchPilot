using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using LaunchPilot.Core.Interfaces;
using LaunchPilot.Core.Models.Runtime;

namespace LaunchPilot.Windows.Processes;

public sealed class WindowsProcessLauncher : IProcessLauncher
{
    public Task<ProcessLaunchResult> StartAsync(
        ProcessLaunchRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Process.Start and filesystem checks are synchronous. Run them away
        // from the WPF dispatcher to avoid blocking the UI.
        return Task.Run(
            () => StartCore(request, cancellationToken),
            cancellationToken);
    }

    private static ProcessLaunchResult StartCore(
        ProcessLaunchRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!ProcessStartInfoFactory.TryCreate(
                request,
                out var startInfo,
                out var error))
        {
            return ProcessLaunchResult.Failed(error);
        }

        // Last cooperative cancellation point before the external side effect.
        cancellationToken.ThrowIfCancellationRequested();

        Process? process;

        try
        {
            process = Process.Start(startInfo);
        }
        catch (Win32Exception exception)
        {
            return ProcessLaunchResult.Failed(
                $"Windows could not start the executable (error {exception.NativeErrorCode}).");
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or
            IOException or
            UnauthorizedAccessException or
            ArgumentException or
            NotSupportedException or
            SecurityException)
        {
            return ProcessLaunchResult.Failed(
                "Unable to start the executable.");
        }

        if (process is null)
        {
            return ProcessLaunchResult.Failed(
                "Process startup could not be confirmed.");
        }

        // Disposing the Process wrapper releases its resources, not the
        // launched application. Never kill a process as cancellation rollback.
        using (process)
        {
            try
            {
                var identity = new ProcessIdentity(
                    process.Id,
                    new DateTimeOffset(process.StartTime.ToUniversalTime()));

                return ProcessLaunchResult.Started(identity);
            }
            catch (Exception exception) when (
                exception is Win32Exception or
                InvalidOperationException or
                NotSupportedException or
                UnauthorizedAccessException or
                ArgumentException or
                SecurityException)
            {
                // A process may have exited before its identity was captured.
                // Do not report a successful launch as a startup failure.
                return ProcessLaunchResult.StartedWithoutIdentity(
                    "The process was started, but its identity is unavailable.");
            }
        }
    }
}
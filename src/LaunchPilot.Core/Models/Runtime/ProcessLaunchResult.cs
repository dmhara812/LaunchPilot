using LaunchPilot.Core.Enums;

namespace LaunchPilot.Core.Models.Runtime;

public sealed record ProcessLaunchResult
{
    public ProcessLaunchStatus Status { get; }

    public ProcessIdentity? Process { get; }

    public string? Message { get; }

    private ProcessLaunchResult(
        ProcessLaunchStatus status,
        ProcessIdentity? process,
        string? message)
    {
        Status = status;
        Process = process;
        Message = message;
    }

    public static ProcessLaunchResult Started(
        ProcessIdentity process)
    {
        ArgumentNullException.ThrowIfNull(process);

        return new ProcessLaunchResult(
            ProcessLaunchStatus.Started,
            process,
            null);
    }

    public static ProcessLaunchResult StartedWithoutIdentity(
        string? message = null)
    {
        return new ProcessLaunchResult(
            ProcessLaunchStatus.StartedWithoutIdentity,
            null,
            message);
    }

    public static ProcessLaunchResult Failed(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        return new ProcessLaunchResult(
            ProcessLaunchStatus.Failed,
            null,
            message);
    }
}
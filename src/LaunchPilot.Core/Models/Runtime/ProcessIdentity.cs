namespace LaunchPilot.Core.Models.Runtime;

public sealed record ProcessIdentity
{
    public int ProcessId { get; }

    public DateTimeOffset StartTimeUtc { get; }

    public ProcessIdentity(
        int processId,
        DateTimeOffset startTime)
    {
        if (processId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(processId),
                "Process identifier must be positive.");
        }

        ProcessId = processId;
        StartTimeUtc = startTime.ToUniversalTime();
    }
}
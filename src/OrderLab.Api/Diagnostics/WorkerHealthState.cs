namespace OrderLab.Api.Diagnostics;

public sealed class WorkerHealthState
{
    private readonly object _sync = new();

    public DateTimeOffset? LastCycleStarted { get; private set; }

    public DateTimeOffset? LastSuccessfulCycle { get; private set; }

    public string? LastError { get; private set; }

    public void MarkCycleStarted(DateTimeOffset now)
    {
        lock (_sync)
        {
            LastCycleStarted = now;
        }
    }

    public void MarkCycleSucceeded(DateTimeOffset now)
    {
        lock (_sync)
        {
            LastSuccessfulCycle = now;
            LastError = null;
        }
    }

    public void MarkCycleFailed(string error)
    {
        lock (_sync)
        {
            LastError = error.Length > 256 ? error[..256] : error;
        }
    }

    public WorkerHealthSnapshot Snapshot(DateTimeOffset now, TimeSpan staleAfter)
    {
        lock (_sync)
        {
            TimeSpan? age = LastSuccessfulCycle is null ? null : now - LastSuccessfulCycle.Value;
            return new WorkerHealthSnapshot(
                LastCycleStarted,
                LastSuccessfulCycle,
                age,
                LastSuccessfulCycle is not null && age <= staleAfter,
                LastError);
        }
    }
}

public sealed record WorkerHealthSnapshot(
    DateTimeOffset? LastCycleStarted,
    DateTimeOffset? LastSuccessfulCycle,
    TimeSpan? LastSuccessAge,
    bool IsHealthy,
    string? LastError);

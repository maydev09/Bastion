namespace Bastion.BuildingBlocks.Jobs;

public static class IntervalSchedule
{
    // How long a job whose last run did not succeed (or that never ran) waits at most, also with a long interval.
    public static readonly TimeSpan MaxRetryDelay = TimeSpan.FromDays(1);

    // One interval after the last run was queued; the last run comes from the database, so a restart does not move it and
    // a manual run counts too. A run due while the application was off starts at once. When the last run failed, was
    // canceled or interrupted, or is still working, the next try comes after the interval but at most a day later; a job
    // that never ran counts the same from the application's start. Outside the window [from, until) the start of the
    // next window instead.
    public static DateTimeOffset NextRun(
        DateTimeOffset now,
        DateTimeOffset applicationStartedAt,
        JobRun? last,
        TimeSpan every,
        TimeOnly? from,
        TimeOnly? until,
        TimeZoneInfo timeZone)
    {
        var retry = every < MaxRetryDelay ? every : MaxRetryDelay;
        var next = last switch
        {
            null => applicationStartedAt + retry,
            { FinishedAt: null } => now + retry,
            { Status: JobRunStatus.Succeeded } => last.QueuedAt + every,
            _ => last.QueuedAt + retry,
        };
        if (next < now)
        {
            next = now;
        }

        if (from is not { } start || until is not { } end)
        {
            return next;
        }

        var local = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(next, timeZone).DateTime);
        var inWindow = start < end ? local >= start && local < end : local >= start || local < end;
        return inWindow ? next : DailySchedule.NextRun(next, start, timeZone);
    }
}

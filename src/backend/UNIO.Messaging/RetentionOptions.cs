namespace UNIO.Messaging;

/// <summary>
/// How long finished messaging bookkeeping is kept. The inbox window must stay longer than any broker redelivery
/// horizon, otherwise a redelivered message could be processed twice after its dedupe row was pruned.
/// </summary>
public sealed class RetentionOptions
{
    public const string Section = "Retention";
    /// <summary>How often the pruning job runs.</summary>
    public int IntervalMinutes { get; set; } = 60;
    /// <summary>Published outbox rows older than this are deleted. Unpublished rows are never deleted.</summary>
    public int PublishedOutboxDays { get; set; } = 7;
    /// <summary>Inbox dedupe rows older than this are deleted.</summary>
    public int InboxDays { get; set; } = 14;
    /// <summary>Worker registrations not seen for this long are deleted (restarts create new instance ids).</summary>
    public int WorkerHours { get; set; } = 24;

    public TimeSpan Interval => TimeSpan.FromMinutes(Math.Max(1, IntervalMinutes));
}

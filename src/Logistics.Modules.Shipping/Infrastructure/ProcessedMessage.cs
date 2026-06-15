namespace Logistics.Modules.Shipping.Infrastructure;

/// <summary>
/// Inbox row recording an already-handled event. PK is the event's EventId, so a
/// second delivery of the same event is detected and skipped (idempotent consumer).
/// </summary>
public class ProcessedMessage
{
    public Guid EventId { get; private set; }
    public DateTimeOffset ProcessedAt { get; private set; }

    private ProcessedMessage() { } // EF Core

    public static ProcessedMessage For(Guid eventId)
    {
        return new ProcessedMessage
        {
            EventId = eventId,
            ProcessedAt = DateTimeOffset.UtcNow,
        };
    }
}

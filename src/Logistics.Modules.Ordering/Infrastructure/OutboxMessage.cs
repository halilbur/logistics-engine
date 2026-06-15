using System.Text.Json;

namespace Logistics.Modules.Ordering.Infrastructure;

/// <summary>
/// Transactional outbox row. Written in the same transaction as the business change,
/// later read and published by the outbox dispatcher (plan 2).
/// </summary>
/// <remarks>
/// <c>Type</c> stores the event's logical short name (e.g. "OrderCreated"), not an
/// assembly-qualified type name. The plan-2 outbox dispatcher routes the already-serialized
/// <c>Payload</c> to a Kafka topic by mapping this logical name via an explicit registry —
/// deliberately decoupling persisted outbox data from CLR/assembly identity (which would be
/// brittle across renames and assembly version bumps).
/// </remarks>
public class OutboxMessage
{
    public Guid Id { get; private set; }
    public string Type { get; private set; } = default!;
    public string Payload { get; private set; } = default!;
    public DateTimeOffset OccurredAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }

    private OutboxMessage() { } // EF Core

    public static OutboxMessage From<T>(T @event)
    {
        return new OutboxMessage
        {
            Id = Guid.NewGuid(),
            Type = typeof(T).Name,
            Payload = JsonSerializer.Serialize(@event),
            OccurredAt = DateTimeOffset.UtcNow,
            ProcessedAt = null,
        };
    }

    public void MarkProcessed()
    {
        ProcessedAt = DateTimeOffset.UtcNow;
    }
}
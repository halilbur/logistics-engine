namespace Logistics.Contracts;

/// <summary>Published when an order is placed. EventId is the idempotency/dedup key.</summary>
public record OrderCreated(
    Guid EventId,
    Guid OrderId,
    Guid CustomerId,
    DateTimeOffset OccurredAt,
    IReadOnlyList<OrderCreatedItem> Items);

public record OrderCreatedItem(Guid ProductId, int Quantity, decimal Price);

namespace Logistics.Modules.Shipping.Domain;

/// <summary>
/// A shipment created in reaction to an OrderCreated event. Rich/encapsulated:
/// private setters, a private ctor for EF Core, and a static Create factory.
/// </summary>
public class Shipment
{
    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid CustomerId { get; private set; }
    public ShipmentStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private Shipment() { } // EF Core

    public static Shipment Create(Guid orderId, Guid customerId)
    {
        return new Shipment
        {
            Id = Guid.NewGuid(),
            OrderId = orderId,
            CustomerId = customerId,
            Status = ShipmentStatus.Created,
            CreatedAt = DateTimeOffset.UtcNow,
        };
    }
}

public enum ShipmentStatus { Created }

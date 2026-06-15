using Logistics.Modules.Shipping.Domain;
using Logistics.Modules.Shipping.Infrastructure;
using Xunit;

namespace Logistics.UnitTests;

public class ShipmentTests
{
    [Fact]
    public void Create_sets_order_and_customer_and_starts_Created()
    {
        var orderId = Guid.NewGuid();
        var customerId = Guid.NewGuid();

        var shipment = Shipment.Create(orderId, customerId);

        Assert.NotEqual(Guid.Empty, shipment.Id);
        Assert.Equal(orderId, shipment.OrderId);
        Assert.Equal(customerId, shipment.CustomerId);
        Assert.Equal(ShipmentStatus.Created, shipment.Status);
    }

    [Fact]
    public void ProcessedMessage_For_keeps_the_event_id()
    {
        var eventId = Guid.NewGuid();

        var processed = ProcessedMessage.For(eventId);

        Assert.Equal(eventId, processed.EventId);
        Assert.NotEqual(default, processed.ProcessedAt);
    }
}

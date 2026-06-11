using System.Text.Json;
using Logistics.Contracts;
using Logistics.Modules.Ordering.Infrastructure;
using Xunit;

namespace Logistics.UnitTests;

public class OutboxMessageTests
{
    [Fact]
    public void From_sets_type_name_and_serializes_payload()
    {
        var evt = new OrderCreated(
            EventId: Guid.NewGuid(),
            OrderId: Guid.NewGuid(),
            CustomerId: Guid.NewGuid(),
            OccurredAt: DateTimeOffset.UtcNow,
            Items: new[] { new OrderCreatedItem(Guid.NewGuid(), 2, 49.90m) });

        var message = OutboxMessage.From(evt);

        Assert.Equal(nameof(OrderCreated), message.Type);
        Assert.NotEqual(Guid.Empty, message.Id);
        Assert.Null(message.ProcessedAt);

        var roundTrip = JsonSerializer.Deserialize<OrderCreated>(message.Payload);
        Assert.Equal(evt.EventId, roundTrip!.EventId);
        Assert.Equal(evt.OrderId, roundTrip.OrderId);
    }
}
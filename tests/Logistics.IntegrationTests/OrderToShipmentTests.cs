using System.Net.Http.Json;
using System.Text.Json;
using Confluent.Kafka;
using Logistics.Contracts;
using Logistics.Modules.Shipping.Domain;
using Logistics.Modules.Shipping.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Logistics.IntegrationTests;

public class OrderToShipmentTests(EventFlowApiFactory factory) : IClassFixture<EventFlowApiFactory>
{
    [Fact]
    public async Task Placing_an_order_eventually_creates_one_Shipment()
    {
        var client = factory.CreateClient();
        var customerId = Guid.NewGuid();

        var response = await client.PostAsJsonAsync("/api/orders", new
        {
            customerId,
            items = new[] { new { productId = Guid.NewGuid(), quantity = 1, price = 9.99m } }
        });
        response.EnsureSuccessStatusCode();
        var orderId = await response.Content.ReadFromJsonAsync<Guid>();

        var shipment = await WaitForShipmentAsync(orderId, TimeSpan.FromSeconds(30));

        Assert.NotNull(shipment);
        Assert.Equal(customerId, shipment!.CustomerId);
        Assert.Equal(ShipmentStatus.Created, shipment.Status);
    }

    [Fact]
    public async Task Duplicate_OrderCreated_yields_exactly_one_Shipment()
    {
        // Produce the SAME event (same EventId) twice, directly to the topic, to
        // exercise the consumer's inbox dedup without depending on dispatcher timing.
        var evt = new OrderCreated(
            EventId: Guid.NewGuid(),
            OrderId: Guid.NewGuid(),
            CustomerId: Guid.NewGuid(),
            OccurredAt: DateTimeOffset.UtcNow,
            Items: new[] { new OrderCreatedItem(Guid.NewGuid(), 1, 5m) });
        var json = JsonSerializer.Serialize(evt);

        using (var producer = new ProducerBuilder<string, string>(
                   new ProducerConfig { BootstrapServers = factory.BootstrapServers }).Build())
        {
            var message = new Message<string, string> { Key = evt.EventId.ToString(), Value = json };
            await producer.ProduceAsync("orders.events", message);
            await producer.ProduceAsync("orders.events", message);
            producer.Flush(TimeSpan.FromSeconds(5));
        }

        // Wait until the first delivery is handled.
        var shipment = await WaitForShipmentAsync(evt.OrderId, TimeSpan.FromSeconds(30));
        Assert.NotNull(shipment);

        // Give the consumer time to (not) act on the duplicate, then assert exactly one.
        await Task.Delay(2000);

        using var scope = factory.WorkerServices.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShippingDbContext>();
        var count = await db.Shipments.CountAsync(s => s.OrderId == evt.OrderId);
        Assert.Equal(1, count);
    }

    private async Task<Shipment?> WaitForShipmentAsync(Guid orderId, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            using var scope = factory.WorkerServices.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ShippingDbContext>();
            var shipment = await db.Shipments.FirstOrDefaultAsync(s => s.OrderId == orderId);
            if (shipment is not null) return shipment;
            await Task.Delay(250);
        }
        return null;
    }
}

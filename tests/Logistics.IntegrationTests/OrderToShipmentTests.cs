using System.Net.Http.Json;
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

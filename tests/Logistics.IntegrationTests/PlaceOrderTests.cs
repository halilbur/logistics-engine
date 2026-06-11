using System.Net.Http.Json;
using System.Text.Json;
using Logistics.Contracts;
using Logistics.Modules.Ordering.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Logistics.IntegrationTests;

public class PlaceOrderTests : IClassFixture<OrderingApiFactory>
{
    private readonly OrderingApiFactory _factory;

    public PlaceOrderTests(OrderingApiFactory factory) => _factory = factory;

    [Fact]
    public async Task PlaceOrder_persists_order_and_one_OrderCreated_outbox_message()
    {
        var client = _factory.CreateClient();
        var command = new
        {
            customerId = Guid.NewGuid(),
            items = new[] { new { productId = Guid.NewGuid(), quantity = 2, price = 49.90m } }
        };

        var response = await client.PostAsJsonAsync("/api/orders", command);
        response.EnsureSuccessStatusCode();
        var orderId = await response.Content.ReadFromJsonAsync<Guid>();

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();

        // Scope assertions to this order's id so the test stays correct as more
        // order-placing tests share the same container/schema.
        Assert.True(await ctx.Orders.AnyAsync(o => o.Id == orderId));

        var messages = await ctx.OutboxMessages.ToListAsync();
        var message = Assert.Single(messages, m =>
            m.Type == nameof(OrderCreated) &&
            JsonSerializer.Deserialize<OrderCreated>(m.Payload)!.OrderId == orderId);
        Assert.Null(message.ProcessedAt);
    }
}

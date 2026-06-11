using Logistics.Contracts;
using Logistics.Modules.Ordering.Domain;
using Logistics.Modules.Ordering.Infrastructure;
using Logistics.Shared.Abstractions;
using MediatR;

namespace Logistics.Modules.Ordering.Features.PlaceOrder;

public record PlaceOrderCommand(Guid CustomerId, List<OrderItemDto> Items) : IRequest<Guid>;
public record OrderItemDto(Guid ProductId, int Quantity, decimal Price);

public class PlaceOrderHandler(OrderingDbContext db)
    : IRequestHandler<PlaceOrderCommand, Guid>, IScopedService
{
    public async Task<Guid> Handle(PlaceOrderCommand request, CancellationToken ct)
    {
        var order = Order.Create(request.CustomerId);

        foreach (var item in request.Items)
        {
            order.AddItem(item.ProductId, item.Quantity, item.Price);
        }

        db.Orders.Add(order);

        // Build the event from the persisted aggregate (order.Items), not the request,
        // so the event always reflects what was actually stored.
        var @event = new OrderCreated(
            EventId: Guid.NewGuid(),
            OrderId: order.Id,
            CustomerId: order.CustomerId,
            OccurredAt: DateTimeOffset.UtcNow,
            Items: order.Items
                .Select(i => new OrderCreatedItem(i.ProductId, i.Quantity, i.Price))
                .ToList());

        // Same SaveChanges => order + outbox row commit atomically (transactional outbox).
        db.OutboxMessages.Add(OutboxMessage.From(@event));

        await db.SaveChangesAsync(ct);

        return order.Id;
    }
}
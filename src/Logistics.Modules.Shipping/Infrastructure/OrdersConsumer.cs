using System.Text.Json;
using Confluent.Kafka;
using Logistics.Contracts;
using Logistics.Modules.Shipping.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Logistics.Modules.Shipping.Infrastructure;

/// <summary>
/// Consumes orders.events. For each OrderCreated, idempotently creates a Shipment:
/// the inbox row (ProcessedMessages, PK = EventId) and the Shipment are written in one
/// SaveChanges, then the offset is committed (manual commit, at-least-once).
/// </summary>
public class OrdersConsumer(
    IServiceScopeFactory scopeFactory,
    ConsumerConfig consumerConfig,
    ILogger<OrdersConsumer> logger) : BackgroundService
{
    private const string Topic = "orders.events";

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
        // Consume() blocks; run the loop on a background thread so host startup is not blocked.
        => Task.Run(() => ConsumeLoop(stoppingToken), stoppingToken);

    private async Task ConsumeLoop(CancellationToken ct)
    {
        using var consumer = new ConsumerBuilder<string, string>(consumerConfig).Build();
        consumer.Subscribe(Topic);

        while (!ct.IsCancellationRequested)
        {
            ConsumeResult<string, string>? result;
            try
            {
                result = consumer.Consume(TimeSpan.FromMilliseconds(500));
            }
            catch (ConsumeException ex)
            {
                logger.LogError(ex, "Kafka consume error");
                continue;
            }

            if (result?.Message is null) continue;

            try
            {
                var evt = JsonSerializer.Deserialize<OrderCreated>(result.Message.Value)
                          ?? throw new InvalidOperationException("OrderCreated payload was null");

                await HandleAsync(evt, ct);

                consumer.Commit(result);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Graceful shutdown — exit the loop cleanly (mirrors the Ordering dispatcher).
                break;
            }
            catch (Exception ex)
            {
                // Thin spine: transient failures retry (offset NOT committed).
                // Retry-count + DLQ arrive in the next increment.
                logger.LogError(ex, "Failed to handle orders.events message; will retry");
            }
        }

        consumer.Close();
    }

    private async Task HandleAsync(OrderCreated evt, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShippingDbContext>();

        if (await db.ProcessedMessages.AnyAsync(p => p.EventId == evt.EventId, ct))
        {
            // Already handled — skip (idempotent).
            return;
        }

        db.Shipments.Add(Shipment.Create(evt.OrderId, evt.CustomerId));
        db.ProcessedMessages.Add(ProcessedMessage.For(evt.EventId));

        // One SaveChanges => shipment + inbox row commit atomically.
        await db.SaveChangesAsync(ct);
    }
}

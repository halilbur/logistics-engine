using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Logistics.Modules.Ordering.Infrastructure;

/// <summary>
/// Polls the Ordering outbox for unprocessed rows, publishes them to orders.events,
/// and marks them processed. At-least-once: a crash after produce but before
/// SaveChanges republishes the row — the consumer dedups on EventId.
/// </summary>
public class OrderingOutboxDispatcher(
    IServiceScopeFactory scopeFactory,
    IProducer<string, string> producer,
    ILogger<OrderingOutboxDispatcher> logger) : BackgroundService
{
    private const string Topic = "orders.events";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DispatchPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Outbox dispatch cycle failed");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), stoppingToken);
        }
    }

    private async Task DispatchPendingAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();

        var pending = await db.OutboxMessages
            .Where(m => m.ProcessedAt == null)
            .OrderBy(m => m.OccurredAt)
            .Take(50)
            .ToListAsync(ct);

        if (pending.Count == 0) return;

        foreach (var message in pending)
        {
            await producer.ProduceAsync(
                Topic,
                new Message<string, string> { Key = message.Id.ToString(), Value = message.Payload },
                ct);

            message.MarkProcessed();
        }

        await db.SaveChangesAsync(ct);
    }
}

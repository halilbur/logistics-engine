using Logistics.Modules.Ordering.Infrastructure;
using Logistics.Modules.Shipping;
using Logistics.Modules.Shipping.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;
using Xunit;

namespace Logistics.IntegrationTests;

/// <summary>
/// Hosts the API (with the Ordering dispatcher) AND the Shipping worker's background
/// services in this one test process, both pointed at a shared Postgres + Kafka.
/// Approved in-process deviation from the spec's "separate OS process" decision,
/// still Kafka-mediated across separate schemas/DbContexts.
/// </summary>
public class EventFlowApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .Build();

    private readonly KafkaContainer _kafka = new KafkaBuilder()
        .WithImage("confluentinc/cp-kafka:7.6.1")
        .Build();

    private IHost _worker = default!;

    /// <summary>Bootstrap address with any scheme stripped (Confluent.Kafka wants host:port).</summary>
    public string BootstrapServers { get; private set; } = default!;

    /// <summary>Service provider of the Shipping worker host — used to read shipping data in assertions.</summary>
    public IServiceProvider WorkerServices => _worker.Services;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Containers are started (and BootstrapServers set) before Services is accessed.
        builder.UseSetting("ConnectionStrings:Database", _db.GetConnectionString());
        builder.UseSetting("Kafka:BootstrapServers", BootstrapServers);
        builder.UseEnvironment("Development");
    }

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_db.StartAsync(), _kafka.StartAsync());

        var raw = _kafka.GetBootstrapAddress();
        BootstrapServers = raw.Contains("://") ? raw[(raw.IndexOf("://", StringComparison.Ordinal) + 3)..] : raw;

        // Migrate the Ordering schema via the API's DI.
        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Database.MigrateAsync();
        }

        // Build + start the Shipping worker host (the consumer) against the same containers.
        _worker = Host.CreateDefaultBuilder()
            .ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = _db.GetConnectionString(),
                ["Kafka:BootstrapServers"] = BootstrapServers,
            }))
            .ConfigureServices((ctx, services) => services.AddShippingModule(ctx.Configuration))
            .Build();

        using (var scope = _worker.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ShippingDbContext>().Database.MigrateAsync();
        }

        await _worker.StartAsync();
    }

    public new async Task DisposeAsync()
    {
        // Guard: if InitializeAsync threw before _worker was built, still tear down containers.
        if (_worker is not null)
        {
            await _worker.StopAsync();
            _worker.Dispose();
        }
        await _kafka.DisposeAsync();
        await _db.DisposeAsync();
        await base.DisposeAsync();
    }
}

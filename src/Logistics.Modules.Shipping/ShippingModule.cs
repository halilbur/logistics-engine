using Confluent.Kafka;
using Logistics.Modules.Shipping.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Logistics.Modules.Shipping;

public static class ShippingModule
{
    public static IServiceCollection AddShippingModule(this IServiceCollection services, IConfiguration config)
    {
        var connectionString = config.GetConnectionString("Database");

        services.AddDbContext<ShippingDbContext>(options =>
            options.UseNpgsql(connectionString, x =>
                x.MigrationsHistoryTable("__EFMigrationsHistory", "shipping")));

        var bootstrapServers = config["Kafka:BootstrapServers"];
        if (!string.IsNullOrWhiteSpace(bootstrapServers))
        {
            services.AddSingleton(new ConsumerConfig
            {
                BootstrapServers = bootstrapServers,
                GroupId = "shipping-orders",
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false,
            });

            services.AddHostedService<OrdersConsumer>();
        }

        return services;
    }
}

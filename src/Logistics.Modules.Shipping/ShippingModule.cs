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

        // The orders consumer is wired in Task 5 (gated on Kafka:BootstrapServers).

        return services;
    }
}

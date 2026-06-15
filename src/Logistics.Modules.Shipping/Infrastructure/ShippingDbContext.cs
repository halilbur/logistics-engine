using Logistics.Modules.Shipping.Domain;
using Microsoft.EntityFrameworkCore;

namespace Logistics.Modules.Shipping.Infrastructure;

public class ShippingDbContext(DbContextOptions<ShippingDbContext> options) : DbContext(options)
{
    // Was erroneously named "Orders" in the scaffold — fixed.
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("shipping");

        modelBuilder.Entity<Shipment>(builder =>
        {
            builder.HasKey(s => s.Id);
            builder.HasIndex(s => s.OrderId);
        });

        modelBuilder.Entity<ProcessedMessage>(builder =>
        {
            builder.HasKey(p => p.EventId);
        });
    }
}

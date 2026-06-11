using Logistics.Modules.Ordering.Domain;
using Microsoft.EntityFrameworkCore;

namespace Logistics.Modules.Ordering.Infrastructure;

public class OrderingDbContext(DbContextOptions<OrderingDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("ordering");

        modelBuilder.Entity<Order>(builder =>
        {
            builder.HasKey(o => o.Id);
            builder.HasMany(o => o.Items)
                .WithOne()
                .HasForeignKey(i => i.OrderId);
        });

        modelBuilder.Entity<OrderItem>().HasKey(i => i.Id);

        modelBuilder.Entity<OutboxMessage>(builder =>
        {
            builder.HasKey(m => m.Id);
            builder.Property(m => m.Type).IsRequired();
            builder.Property(m => m.Payload).HasColumnType("jsonb").IsRequired();
            // Partial index: the dispatcher only ever polls unprocessed rows.
            builder.HasIndex(m => m.ProcessedAt)
                .HasFilter("\"ProcessedAt\" IS NULL");
        });
    }
}
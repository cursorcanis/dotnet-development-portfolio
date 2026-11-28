using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipTrack.Orders.Api.Domain;

namespace ShipTrack.Orders.Api.Data;

public sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>(e =>
        {
            e.ToTable("Orders");
            e.HasKey(o => o.Id);
            e.Property(o => o.TrackingNumber).HasMaxLength(16).IsRequired();
            e.HasIndex(o => o.TrackingNumber).IsUnique();
            e.Property(o => o.CustomerId).HasMaxLength(64).IsRequired();
            e.Property(o => o.CustomerEmail).HasMaxLength(256).IsRequired();
            e.Property(o => o.CustomerName).HasMaxLength(100);
            e.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(o => o.ServiceLevel).HasConversion<string>().HasMaxLength(20);
            e.Property(o => o.Price).HasPrecision(10, 2);
            e.Property(o => o.RowVersion).IsRowVersion();
            e.Ignore(o => o.TotalWeightKg);

            // Covering index for the dashboard's "my orders, newest first" query.
            e.HasIndex(o => new { o.CustomerId, o.CreatedAt });
            e.HasIndex(o => new { o.Status, o.CreatedAt });

            e.ComplexProperty(o => o.Origin, a => ConfigureAddress(a, "Origin"));
            e.ComplexProperty(o => o.Destination, a => ConfigureAddress(a, "Destination"));

            e.OwnsMany(o => o.Items, i =>
            {
                i.ToTable("OrderItems");
                i.WithOwner().HasForeignKey("OrderId");
                i.HasKey(x => x.Id);
                i.Property(x => x.Description).HasMaxLength(200);
                i.Property(x => x.WeightKg).HasPrecision(8, 3);
            });
            e.Navigation(o => o.Items).HasField("_items");

            e.OwnsMany(o => o.History, h =>
            {
                h.ToTable("OrderStatusHistory");
                h.WithOwner().HasForeignKey("OrderId");
                h.HasKey(x => x.Id);
                h.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
                h.Property(x => x.Note).HasMaxLength(500);
            });
            e.Navigation(o => o.History).HasField("_history");
        });

        // MassTransit transactional outbox: events are committed in the same transaction as the order.
        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
    }

    private static void ConfigureAddress(Microsoft.EntityFrameworkCore.Metadata.Builders.ComplexPropertyBuilder<Address> a, string prefix)
    {
        a.Property(x => x.Line1).HasColumnName($"{prefix}Line1").HasMaxLength(200);
        a.Property(x => x.City).HasColumnName($"{prefix}City").HasMaxLength(100);
        a.Property(x => x.PostalCode).HasColumnName($"{prefix}PostalCode").HasMaxLength(20);
        a.Property(x => x.Country).HasColumnName($"{prefix}Country").HasMaxLength(60);
    }
}

using Microsoft.EntityFrameworkCore;
using Orderflow.Dispatches;

namespace Orderflow.Data;

public sealed class OrderflowDb(DbContextOptions<OrderflowDb> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockBalance> Stock => Set<StockBalance>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> Lines => Set<OrderLine>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<StockMovement> Movements => Set<StockMovement>();
    public DbSet<StockReceipt> Receipts => Set<StockReceipt>();
    public DbSet<OrderEvent> Events => Set<OrderEvent>();

    public DbSet<Dispatch> Dispatches => Set<Dispatch>();
    public DbSet<DispatchJob> DispatchJobs => Set<DispatchJob>();
    public DbSet<DispatchAttempt> DispatchAttempts => Set<DispatchAttempt>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.ConfigureDispatches();

        var product = model.Entity<Product>();
        product.ToTable("products");
        product.Property(p => p.Sku).HasMaxLength(32);
        product.Property(p => p.Name).HasMaxLength(120);
        product.HasIndex(p => p.Sku).IsUnique();

        var stock = model.Entity<StockBalance>();
        stock.ToTable("stock_balances", table => table.HasCheckConstraint(
            "ck_stock_valid", """ "Reserved" >= 0 AND "Physical" >= "Reserved" """));
        stock.HasKey(s => s.ProductId);
        stock.Ignore(s => s.Available);
        stock.HasOne<Product>().WithOne().HasForeignKey<StockBalance>(s => s.ProductId);

        var order = model.Entity<Order>();
        order.ToTable("orders");
        order.Property(o => o.Channel).HasConversion<string>().HasMaxLength(20);
        order.Property(o => o.State).HasConversion<string>().HasMaxLength(24);
        order.Property(o => o.ExternalOrderId).HasMaxLength(64);
        order.Property(o => o.Fingerprint).HasMaxLength(64);
        order.HasIndex(o => new { o.Channel, o.ExternalOrderId }).IsUnique();
        order.HasIndex(o => new { o.CreatedAt, o.Id });
        order.HasIndex(o => new { o.State, o.CreatedAt, o.Id });
        order.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.OrderId);

        var line = model.Entity<OrderLine>();
        line.ToTable("order_lines", table => table.HasCheckConstraint("ck_line_quantity", """ "Quantity" > 0 """));
        line.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        line.HasIndex(l => new { l.OrderId, l.ProductId }).IsUnique();

        var reservation = model.Entity<Reservation>();
        reservation.ToTable("reservations", table =>
            table.HasCheckConstraint("ck_reservation_quantity", """ "Quantity" > 0 """));
        reservation.HasKey(r => r.OrderLineId);
        reservation.HasOne<OrderLine>().WithOne().HasForeignKey<Reservation>(r => r.OrderLineId);
        reservation.Property(r => r.State).HasConversion<string>().HasMaxLength(20);

        var receipt = model.Entity<StockReceipt>();
        receipt.ToTable("stock_receipts", table =>
            table.HasCheckConstraint("ck_receipt_quantity", """ "Quantity" > 0 """));
        receipt.HasKey(r => r.Reference);
        receipt.Property(r => r.Reference).HasMaxLength(64);
        receipt.HasOne<Product>().WithMany().HasForeignKey(r => r.ProductId).OnDelete(DeleteBehavior.Restrict);

        var movement = model.Entity<StockMovement>();
        movement.ToTable("stock_movements");
        movement.Property(m => m.Kind).HasMaxLength(24);
        movement.Property(m => m.Actor).HasMaxLength(64);
        movement.HasOne<Product>().WithMany().HasForeignKey(m => m.ProductId).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<Order>().WithMany().HasForeignKey(m => m.OrderId).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<StockReceipt>().WithMany().HasForeignKey(m => m.ReceiptReference).OnDelete(DeleteBehavior.Restrict);
        movement.HasIndex(m => new { m.ProductId, m.At, m.Id });

        var orderEvent = model.Entity<OrderEvent>();
        orderEvent.ToTable("order_events");
        orderEvent.Property(e => e.Kind).HasMaxLength(24);
        orderEvent.Property(e => e.Actor).HasMaxLength(64);
        orderEvent.Property(e => e.Message).HasMaxLength(512);
        orderEvent.HasOne<Order>().WithMany().HasForeignKey(e => e.OrderId);
        orderEvent.HasIndex(e => new { e.OrderId, e.Id });

        foreach (var seed in OpeningStock())
        {
            product.HasData(seed.Product);
            stock.HasData(new StockBalance { ProductId = seed.Product.Id, Physical = seed.Quantity });
            if (seed.Quantity == 0)
                continue;

            movement.HasData(new StockMovement
            {
                Id = seed.MovementId, ProductId = seed.Product.Id, Kind = "Opening",
                PhysicalDelta = seed.Quantity, Actor = "Başlangıç", At = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero)
            });
        }
    }

    private static IEnumerable<(Product Product, int Quantity, Guid MovementId)> OpeningStock()
    {
        yield return (new Product { Id = Guid.Parse("00000000-0000-0000-0000-000000000011"),
            Sku = "UCL-10", Name = "Matkap ucu seti" }, 10, Guid.Parse("00000000-0000-0000-0001-000000000011"));
        yield return (new Product { Id = Guid.Parse("00000000-0000-0000-0000-000000000012"),
            Sku = "GZL-20", Name = "Koruyucu gözlük" }, 0, Guid.Empty);
        yield return (new Product { Id = Guid.Parse("00000000-0000-0000-0000-000000000013"),
            Sku = "ELV-30", Name = "İş eldiveni" }, 20, Guid.Parse("00000000-0000-0000-0001-000000000013"));
    }
}

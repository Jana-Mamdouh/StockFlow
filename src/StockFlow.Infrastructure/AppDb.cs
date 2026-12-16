using Microsoft.EntityFrameworkCore;
using StockFlow.Domain;
namespace StockFlow.Infrastructure;

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<StockMovement> Movements => Set<StockMovement>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Product>(e =>
        {
            e.ToTable("Products", t => {
                t.HasCheckConstraint("CK_Products_Stock", "[OnHand] >= 0 AND [Reserved] >= 0 AND [Reserved] <= [OnHand]");
                t.HasCheckConstraint("CK_Products_Price", "[Price] >= 0");
            });
            e.HasIndex(x => x.Sku).IsUnique();
            e.Property(x => x.Sku).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Price).HasPrecision(18, 2);
            e.Property(x => x.OnHand);
            e.Property(x => x.Reserved);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<Order>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.IdempotencyKey }).IsUnique();
            e.Property(x => x.IdempotencyKey).HasMaxLength(100);
            e.HasIndex(x => new { x.Status, x.ExpiresAt });
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.OrderId);
            e.Property(x => x.Status);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<OrderLine>().Property(x => x.UnitPrice).HasPrecision(18, 2);
        b.Entity<OrderLine>().HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<StockMovement>().HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<User>().HasIndex(x => x.Email).IsUnique();
        b.Entity<User>().Property(x => x.Email).HasMaxLength(254);
        b.Entity<StockMovement>().HasIndex(x => new { x.ProductId, x.Id });
    }
}

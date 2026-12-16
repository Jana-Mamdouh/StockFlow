using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace StockFlow.Infrastructure.Migrations;

[DbContext(typeof(AppDb))]
public sealed class AppDbModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder) => InitialInventoryModel.Build(modelBuilder);
}

// Frozen initial schema. Keep this definition unchanged when adding further migrations.
internal static class InitialInventoryModel
{
    public static void Build(ModelBuilder b)
    {
        b.HasAnnotation("ProductVersion", "8.0.11").HasAnnotation("Relational:MaxIdentifierLength", 128);
        SqlServerModelBuilderExtensions.UseIdentityColumns(b);
        b.Entity("StockFlow.Domain.Product", e =>
        {
            e.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("int");
            e.Property<string>("Sku").IsRequired().HasMaxLength(64).HasColumnType("nvarchar(64)");
            e.Property<string>("Name").IsRequired().HasMaxLength(200).HasColumnType("nvarchar(200)");
            e.Property<decimal>("Price").HasPrecision(18,2).HasColumnType("decimal(18,2)");
            e.Property<int>("OnHand").HasColumnType("int");
            e.Property<int>("Reserved").HasColumnType("int");
            e.Property<byte[]>("Version").IsRequired().IsRowVersion().HasColumnType("rowversion");
            e.HasKey("Id"); e.HasIndex("Sku").IsUnique();
            e.ToTable("Products", t => {
                t.HasCheckConstraint("CK_Products_Stock", "[OnHand] >= 0 AND [Reserved] >= 0 AND [Reserved] <= [OnHand]");
                t.HasCheckConstraint("CK_Products_Price", "[Price] >= 0");
            });
        });
        b.Entity("StockFlow.Domain.User", e => {
            e.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("int");
            e.Property<string>("Email").IsRequired().HasMaxLength(254).HasColumnType("nvarchar(254)");
            e.Property<string>("PasswordHash").IsRequired().HasColumnType("nvarchar(max)");
            e.Property<string>("Role").IsRequired().HasColumnType("nvarchar(max)");
            e.HasKey("Id"); e.HasIndex("Email").IsUnique(); e.ToTable("Users");
        });
        b.Entity("StockFlow.Domain.Order", e => {
            e.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("int");
            e.Property<int>("UserId").HasColumnType("int");
            e.Property<string>("IdempotencyKey").IsRequired().HasMaxLength(100).HasColumnType("nvarchar(100)");
            e.Property<int>("Status").HasColumnType("int");
            e.Property<DateTime>("CreatedAt").HasColumnType("datetime2");
            e.Property<DateTime>("ExpiresAt").HasColumnType("datetime2");
            e.Property<byte[]>("Version").IsRequired().IsRowVersion().HasColumnType("rowversion");
            e.HasKey("Id"); e.HasIndex("UserId","IdempotencyKey").IsUnique(); e.HasIndex("Status","ExpiresAt"); e.ToTable("Orders");
        });
        b.Entity("StockFlow.Domain.OrderLine", e => {
            e.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("int");
            e.Property<int>("OrderId").HasColumnType("int");
            e.Property<int>("ProductId").HasColumnType("int");
            e.Property<int>("Quantity").HasColumnType("int");
            e.Property<decimal>("UnitPrice").HasPrecision(18,2).HasColumnType("decimal(18,2)");
            e.HasKey("Id"); e.HasIndex("OrderId"); e.HasIndex("ProductId"); e.ToTable("OrderLine");
        });
        b.Entity("StockFlow.Domain.StockMovement", e => {
            e.Property<long>("Id").ValueGeneratedOnAdd().HasColumnType("bigint");
            e.Property<int>("ProductId").HasColumnType("int");
            e.Property<int>("OnHandDelta").HasColumnType("int");
            e.Property<int>("ReservedDelta").HasColumnType("int");
            e.Property<string>("Reason").IsRequired().HasColumnType("nvarchar(max)");
            e.Property<int?>("UserId").HasColumnType("int");
            e.Property<DateTime>("At").HasColumnType("datetime2");
            e.HasKey("Id"); e.HasIndex("ProductId","Id"); e.ToTable("Movements");
        });
        b.Entity("StockFlow.Domain.OutboxMessage", e => {
            e.Property<long>("Id").ValueGeneratedOnAdd().HasColumnType("bigint");
            e.Property<string>("Message").IsRequired().HasColumnType("nvarchar(max)");
            e.Property<DateTime>("CreatedAt").HasColumnType("datetime2");
            e.Property<DateTime?>("ProcessedAt").HasColumnType("datetime2");
            e.HasKey("Id"); e.ToTable("Outbox");
        });
        b.Entity("StockFlow.Domain.OrderLine", e=>{
            e.HasOne("StockFlow.Domain.Order",null).WithMany("Lines").HasForeignKey("OrderId").OnDelete(DeleteBehavior.Cascade).IsRequired();
            e.HasOne("StockFlow.Domain.Product","Product").WithMany().HasForeignKey("ProductId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            e.Navigation("Product");
        });
        b.Entity("StockFlow.Domain.StockMovement", e=>{
            e.HasOne("StockFlow.Domain.Product","Product").WithMany().HasForeignKey("ProductId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            e.Navigation("Product");
        });
        b.Entity("StockFlow.Domain.Order", e=>e.Navigation("Lines"));
    }
}

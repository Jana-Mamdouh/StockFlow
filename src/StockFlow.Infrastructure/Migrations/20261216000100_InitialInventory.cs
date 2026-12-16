using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace StockFlow.Infrastructure.Migrations;

[DbContext(typeof(AppDb))]
[Migration("20261216000100_InitialInventory")]
public partial class InitialInventory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE [Products] (
                [Id] int IDENTITY NOT NULL CONSTRAINT [PK_Products] PRIMARY KEY,
                [Sku] nvarchar(64) NOT NULL,
                [Name] nvarchar(200) NOT NULL,
                [Price] decimal(18,2) NOT NULL,
                [OnHand] int NOT NULL,
                [Reserved] int NOT NULL,
                [Version] rowversion NOT NULL,
                CONSTRAINT [CK_Products_Stock] CHECK ([OnHand] >= 0 AND [Reserved] >= 0 AND [Reserved] <= [OnHand]),
                CONSTRAINT [CK_Products_Price] CHECK ([Price] >= 0)
            );
            CREATE UNIQUE INDEX [IX_Products_Sku] ON [Products] ([Sku]);
            CREATE TABLE [Users] (
                [Id] int IDENTITY NOT NULL CONSTRAINT [PK_Users] PRIMARY KEY,
                [Email] nvarchar(254) NOT NULL,
                [PasswordHash] nvarchar(max) NOT NULL,
                [Role] nvarchar(max) NOT NULL
            );
            CREATE UNIQUE INDEX [IX_Users_Email] ON [Users] ([Email]);
            CREATE TABLE [Orders] (
                [Id] int IDENTITY NOT NULL CONSTRAINT [PK_Orders] PRIMARY KEY,
                [UserId] int NOT NULL,
                [IdempotencyKey] nvarchar(100) NOT NULL,
                [Status] int NOT NULL,
                [CreatedAt] datetime2 NOT NULL,
                [ExpiresAt] datetime2 NOT NULL,
                [Version] rowversion NOT NULL
            );
            CREATE UNIQUE INDEX [IX_Orders_UserId_IdempotencyKey] ON [Orders] ([UserId], [IdempotencyKey]);
            CREATE INDEX [IX_Orders_Status_ExpiresAt] ON [Orders] ([Status], [ExpiresAt]);
            CREATE TABLE [OrderLine] (
                [Id] int IDENTITY NOT NULL CONSTRAINT [PK_OrderLine] PRIMARY KEY,
                [OrderId] int NOT NULL,
                [ProductId] int NOT NULL,
                [Quantity] int NOT NULL,
                [UnitPrice] decimal(18,2) NOT NULL,
                CONSTRAINT [FK_OrderLine_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders]([Id]) ON DELETE CASCADE,
                CONSTRAINT [FK_OrderLine_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products]([Id])
            );
            CREATE INDEX [IX_OrderLine_OrderId] ON [OrderLine] ([OrderId]);
            CREATE INDEX [IX_OrderLine_ProductId] ON [OrderLine] ([ProductId]);
            CREATE TABLE [Movements] (
                [Id] bigint IDENTITY NOT NULL CONSTRAINT [PK_Movements] PRIMARY KEY,
                [ProductId] int NOT NULL,
                [OnHandDelta] int NOT NULL,
                [ReservedDelta] int NOT NULL,
                [Reason] nvarchar(max) NOT NULL,
                [UserId] int NULL,
                [At] datetime2 NOT NULL,
                CONSTRAINT [FK_Movements_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products]([Id])
            );
            CREATE INDEX [IX_Movements_ProductId_Id] ON [Movements] ([ProductId], [Id]);
            CREATE TABLE [Outbox] (
                [Id] bigint IDENTITY NOT NULL CONSTRAINT [PK_Outbox] PRIMARY KEY,
                [Message] nvarchar(max) NOT NULL,
                [CreatedAt] datetime2 NOT NULL,
                [ProcessedAt] datetime2 NULL
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("OrderLine");
        migrationBuilder.DropTable("Movements");
        migrationBuilder.DropTable("Orders");
        migrationBuilder.DropTable("Products");
        migrationBuilder.DropTable("Users");
        migrationBuilder.DropTable("Outbox");
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        InitialInventoryModel.Build(modelBuilder);
}

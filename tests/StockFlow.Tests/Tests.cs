using Microsoft.EntityFrameworkCore;
using StockFlow.Domain;
using StockFlow.Infrastructure;
using Testcontainers.MsSql;
using Xunit;

public class ProductTests
{
    [Fact]
    public void Cannot_reserve_more_than_available()
    {
        var p = new Product();
        p.Receive(2);
        p.Reserve(2);
        Assert.Throws<DomainException>(() => p.Reserve(1));
    }
    [Fact]
    public void Reserve_ship_and_release_preserve_stock_invariants()
    {
        var p = new Product(); p.Receive(10); p.Reserve(6); p.Ship(2); p.Release(4);
        Assert.Equal(8, p.OnHand);
        Assert.Equal(0, p.Reserved);
        Assert.Equal(8, p.Available);
    }

    [Fact]
    public void Invalid_quantities_and_overflow_are_rejected()
    {
        var p = new Product();
        Assert.Throws<DomainException>(() => p.Receive(0));
        p.Receive(int.MaxValue);
        Assert.Throws<DomainException>(() => p.Receive(1));
        Assert.Throws<DomainException>(() => p.Release(1));
    }

    [Fact]
    public void Expired_order_cannot_be_confirmed()
    {
        var o = new Order { ExpiresAt = DateTime.UtcNow.AddMinutes(-1) };
        Assert.Throws<DomainException>(() => o.Confirm(DateTime.UtcNow));
        o.Cancel();
        Assert.Equal(OrderStatus.Cancelled, o.Status);
        Assert.Throws<DomainException>(() => o.Cancel());
    }

}

public class ConcurrencyTests : IAsyncLifetime
{
    private readonly MsSqlContainer _sql = new MsSqlBuilder().Build();
    public Task InitializeAsync() => _sql.StartAsync();
    public Task DisposeAsync() => _sql.DisposeAsync().AsTask();
    private AppDb Db() => new(new DbContextOptionsBuilder<AppDb>().UseSqlServer(_sql.GetConnectionString().Replace("Database=master", "Database=StockFlowTests")).Options);

    [Fact]
    public async Task Last_item_is_sold_only_once()
    {
        var p = new Product { Sku = "A", Name = "A" };
        p.Receive(1);
        await using (var db = Db()) { await db.Database.EnsureCreatedAsync(); db.Add(p); await db.SaveChangesAsync(); }

        async Task<bool> Buy(int user)
        {
            await using var db = Db();
            try { await new OrderService(db).CreateAsync(user, "k", [new(p.Id, 1)]); return true; }
            catch (DomainException) { return false; }
        }

        var results = await Task.WhenAll(Buy(1), Buy(2));
        Assert.Single(results, ok => ok);
    }
}

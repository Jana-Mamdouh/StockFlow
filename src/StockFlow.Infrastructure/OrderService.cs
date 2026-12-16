using Microsoft.EntityFrameworkCore;
using StockFlow.Domain;
namespace StockFlow.Infrastructure;

public record LineRequest(int ProductId, int Quantity);

public class OrderService(AppDb db)
{
    public async Task<Order> CreateAsync(int userId, string key, IReadOnlyList<LineRequest> lines)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 100) throw new DomainException("Invalid Idempotency-Key");
        if (lines is not { Count: > 0 } || lines.Any(l => l.Quantity <= 0)) throw new DomainException("Invalid order lines");

        for (var attempt = 1; ; attempt++)
        {
            var existing = await Find(userId, key);
            if (existing is not null)
            {
                var requested = lines.GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => g.Sum(l => (long)l.Quantity));
                if (existing.Lines.Count != requested.Count || existing.Lines.Any(l => !requested.TryGetValue(l.ProductId, out var q) || q != l.Quantity))
                    throw new DomainException("Idempotency-Key is already associated with a different order");
                return existing;
            }
            try
            {
                var order = new Order { UserId = userId, IdempotencyKey = key, ExpiresAt = DateTime.UtcNow.AddMinutes(15) };
                foreach (var g in lines.GroupBy(l => l.ProductId))
                {
                    var p = await db.Products.FindAsync(g.Key) ?? throw new DomainException("Product not found");
                    var total = g.Sum(x => (long)x.Quantity);
                    if (total > int.MaxValue) throw new DomainException("Quantity is too large");
                    var q = (int)total;
                    var before = p.Available;
                    p.Reserve(q);
                    if (before > 5 && p.Available <= 5) // saved in the same transaction as the order
                        db.Outbox.Add(new OutboxMessage { Message = $"Low stock: {p.Sku}, {p.Available} left" });
                    order.Lines.Add(new OrderLine { ProductId = p.Id, Quantity = q, UnitPrice = p.Price });
                    Log(p.Id, 0, q, "Reserve", userId);
                }
                db.Orders.Add(order);
                await db.SaveChangesAsync(); // one transaction
                return order;
            }
            catch (DbUpdateException) when (attempt < 3)
            {
                db.ChangeTracker.Clear(); // reload fresh stock and retry
            }
        }
    }

    public Task ConfirmAsync(int id, int userId, bool admin) => Change(id, userId, admin, true, "Ship");
    public Task CancelAsync(int id, int userId, bool admin) => Change(id, userId, admin, false, "Cancel");

    public async Task ExpireAsync()
    {
        var ids = await db.Orders.Where(o => o.Status == OrderStatus.Pending && o.ExpiresAt <= DateTime.UtcNow)
            .Select(o => o.Id).Take(50).ToListAsync();
        foreach (var id in ids)
        {
            try { await Change(id, null, true, false, "Expired"); }
            catch (DbUpdateConcurrencyException) { } // picked up next run
            catch (DomainException) { }
            db.ChangeTracker.Clear();
        }
    }

    private Task<Order?> Find(int userId, string key) =>
        db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.UserId == userId && o.IdempotencyKey == key);

    private async Task Change(int id, int? userId, bool admin, bool ship, string reason)
    {
        var o = await db.Orders.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id);
        if (o is null || (!admin && o.UserId != userId)) throw new DomainException("Order not found");
        if (ship) o.Confirm(DateTime.UtcNow); else o.Cancel();
        foreach (var l in o.Lines)
        {
            var p = await db.Products.FindAsync(l.ProductId) ?? throw new DomainException("Product not found");
            if (ship) p.Ship(l.Quantity); else p.Release(l.Quantity);
            Log(p.Id, ship ? -l.Quantity : 0, -l.Quantity, reason, userId);
        }
        await db.SaveChangesAsync();
    }

    private void Log(int productId, int onHand, int reserved, string reason, int? userId) =>
        db.Movements.Add(new StockMovement { ProductId = productId, OnHandDelta = onHand, ReservedDelta = reserved, Reason = reason, UserId = userId });
}

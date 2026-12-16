namespace StockFlow.Domain;

public class DomainException(string message) : Exception(message) { }

public class Product
{
    public int Id { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    public int OnHand { get; private set; }
    public int Reserved { get; private set; }
    public byte[] Version { get; set; } = [];
    public int Available => OnHand - Reserved;

    public void Receive(int q) { Positive(q); if (q > int.MaxValue - OnHand) throw new DomainException("Stock quantity is too large"); OnHand += q; }
    public void Reserve(int q)
    {
        Positive(q);
        if (q > Available) throw new DomainException($"Insufficient stock for {Sku}");
        Reserved += q;
    }
    public void Release(int q) { Positive(q); Check(q); Reserved -= q; }
    public void Ship(int q) { Positive(q); Check(q); Reserved -= q; OnHand -= q; }

    private void Check(int q) { if (q > Reserved) throw new DomainException("Not reserved"); }
    private static void Positive(int q) { if (q <= 0) throw new DomainException("Quantity must be positive"); }
}

public enum OrderStatus { Pending, Confirmed, Cancelled }

public class Order
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public OrderStatus Status { get; private set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public List<OrderLine> Lines { get; set; } = [];
    public byte[] Version { get; set; } = [];

    public void Confirm(DateTime now)
    {
        EnsurePending();
        if (now >= ExpiresAt) throw new DomainException("Reservation expired");
        Status = OrderStatus.Confirmed;
    }
    public void Cancel() { EnsurePending(); Status = OrderStatus.Cancelled; }
    private void EnsurePending() { if (Status != OrderStatus.Pending) throw new DomainException("Order is not pending"); }
}

public class OrderLine
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}

public class StockMovement
{
    public long Id { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int OnHandDelta { get; set; }
    public int ReservedDelta { get; set; }
    public string Reason { get; set; } = "";
    public int? UserId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}

public class User
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "Sales";
}

public class OutboxMessage
{
    public long Id { get; set; }
    public string Message { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ProcessedAt { get; set; }
}

namespace Orderflow.Data;

public enum OrderState { WaitingStock, Reserved, Cancelled, Shipped, DispatchPending }
public enum Channel { Web, Marketplace }
public enum ReservationState { Active, Released, Shipped }

public sealed class Product
{
    public Guid Id { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
}

public sealed class StockBalance
{
    public Guid ProductId { get; set; }
    public int Physical { get; set; }
    public int Reserved { get; set; }
    public int Available => Physical - Reserved;
}

public sealed class Order
{
    public Guid Id { get; set; }
    public Channel Channel { get; set; }
    public string ExternalOrderId { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public OrderState State { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? AssessedAt { get; set; }
    public List<OrderLine> Lines { get; set; } = [];
}

public sealed class OrderLine
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int Quantity { get; set; }
    public int? AvailableAtAssessment { get; set; }
}

public sealed class Reservation
{
    public Guid OrderLineId { get; set; }
    public int Quantity { get; set; }
    public ReservationState State { get; set; }
}

public sealed class StockReceipt
{
    public string Reference { get; set; } = "";
    public Guid ProductId { get; set; }
    public int Quantity { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class StockMovement
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Guid? OrderId { get; set; }
    public string? ReceiptReference { get; set; }
    public string Kind { get; set; } = "";
    public int PhysicalDelta { get; set; }
    public int ReservedDelta { get; set; }
    public string Actor { get; set; } = "";
    public DateTimeOffset At { get; set; }
}

public sealed class OrderEvent
{
    public long Id { get; set; }
    public Guid OrderId { get; set; }
    public string Kind { get; set; } = "";
    public string Actor { get; set; } = "";
    public string Message { get; set; } = "";
    public DateTimeOffset At { get; set; }
}

using Orderflow.Data;
using Orderflow.Dispatches;

namespace Orderflow.Orders;

public sealed record WebOrder(string? OrderNumber, WebLine?[]? Lines);
public sealed record WebLine(string? Sku, int Quantity);
public sealed record MarketplaceOrder(string? OrderId, MarketplaceLine?[]? Items);
public sealed record MarketplaceLine(string? MerchantSku, int Units);
public sealed record CancelOrder(string? Reason);
internal sealed record IntakeLine(string Sku, int Quantity);
public sealed record OrderSummary(Guid Id, Channel Channel, string ExternalOrderId, OrderState State, DateTimeOffset CreatedAt);
public sealed record ReservationView(int Quantity, ReservationState State);
public sealed record OrderLineView(string Sku, string Product, int Quantity, int? AvailableAtAssessment,
    int? Shortage, ReservationView? Reservation);
public sealed record OrderEventView(string Kind, string Actor, string Message, DateTimeOffset At);
public sealed record OrderDetail(Guid Id, Channel Channel, string ExternalOrderId, OrderState State,
    DateTimeOffset CreatedAt, DateTimeOffset? AssessedAt, IReadOnlyList<OrderLineView> Lines,
    IReadOnlyList<OrderEventView> Events, bool WarehouseEnabled, DispatchView? Dispatch);
public sealed record OrderPage(IReadOnlyList<OrderSummary> Items, int Page, bool HasNext);

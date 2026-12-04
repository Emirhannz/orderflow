namespace Orderflow.WarehouseContract;

public sealed record DispatchItem(string Sku, int Quantity);
public sealed record WarehouseRequest(Guid OrderId, DispatchItem[] Lines);
public sealed record WarehouseReceipt(Guid DispatchId, string WarehouseReference, DateTimeOffset ShippedAt, string Status);

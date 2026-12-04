using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Orderflow.Inventory;

public sealed record StockView(string Sku, string Product, int Physical, int Reserved, int Available);
public sealed record StockMovementView(Guid Id, Guid? OrderId, string? ReceiptReference, string Kind,
    int PhysicalDelta, int ReservedDelta, string Actor, DateTimeOffset At);
public sealed record ReceiveStock(string? Sku, int Quantity, string? Reference);
public sealed record ReceiptView(string Reference, string Sku, int Quantity, DateTimeOffset CreatedAt);

[ApiController, Authorize, Route("api/v1/inventory")]
public sealed class InventoryController(InventoryService inventory) : ControllerBase
{
    [HttpGet]
    public Task<List<StockView>> List(CancellationToken ct) => inventory.List(ct);

    [HttpGet("{sku}/movements")]
    public Task<List<StockMovementView>> Movements(string sku, CancellationToken ct) => inventory.Movements(sku, ct);

    [HttpPost("receipts")]
    public async Task<ActionResult<ReceiptView>> Receive(ReceiveStock request, CancellationToken ct)
    {
        var (receipt, created) = await inventory.Receive(request, User.Identity!.Name!, ct);
        return created ? StatusCode(201, receipt) : Ok(receipt);
    }
}

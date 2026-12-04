using System.Data;
using Microsoft.EntityFrameworkCore;
using Orderflow.Data;
using Orderflow.Orders;

namespace Orderflow.Inventory;

public sealed class InventoryService(OrderflowDb db, OrderTransitions transitions, TimeProvider clock)
{
    public Task<List<StockView>> List(CancellationToken ct) =>
        (from product in db.Products.AsNoTracking()
         join balance in db.Stock.AsNoTracking() on product.Id equals balance.ProductId
         orderby product.Sku
         select new StockView(product.Sku, product.Name, balance.Physical, balance.Reserved,
             balance.Physical - balance.Reserved)).ToListAsync(ct);

    public async Task<List<StockMovementView>> Movements(string sku, CancellationToken ct)
    {
        var product = await GetProduct(Input.Sku(sku), ct);
        return await db.Movements.AsNoTracking().Where(m => m.ProductId == product.Id)
            .OrderByDescending(m => m.At).ThenByDescending(m => m.Id).Take(50)
            .Select(m => new StockMovementView(m.Id, m.OrderId, m.ReceiptReference, m.Kind,
                m.PhysicalDelta, m.ReservedDelta, m.Actor, m.At)).ToListAsync(ct);
    }

    public async Task<(ReceiptView Receipt, bool Created)> Receive(ReceiveStock request, string actor, CancellationToken ct)
    {
        var sku = Input.Sku(request.Sku);
        var reference = Input.Required(request.Reference, "reference", 64);
        var quantity = Input.Quantity(request.Quantity);
        var product = await GetProduct(sku, ct);
        var at = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var inserted = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO stock_receipts ("Reference", "ProductId", "Quantity", "CreatedAt")
            VALUES ({reference}, {product.Id}, {quantity}, {at})
            ON CONFLICT ("Reference") DO NOTHING
            """, ct);

        if (inserted == 0)
        {
            var existing = await db.Receipts.AsNoTracking().SingleAsync(r => r.Reference == reference, ct);
            if (existing.ProductId != product.Id || existing.Quantity != quantity)
                throw new ApiFault(409, "ReceiptContentConflict", "Bu teslimat referansı başka bir içerikle kayıtlı.", field: "reference");
            await transaction.CommitAsync(ct);
            return (new(reference, sku, quantity, existing.CreatedAt), false);
        }

        var stock = (await transitions.LockStock([product.Id], ct))[product.Id];
        if (stock.Physical > int.MaxValue - quantity)
            throw new ApiFault(409, "StockCapacity", "Stok sayacı bu girişi kabul edemiyor.", field: "quantity");
        stock.Physical += quantity;
        transitions.Movement(product.Id, null, reference, "Receive", quantity, 0, actor);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (new(reference, sku, quantity, at), true);
    }

    private async Task<Product> GetProduct(string sku, CancellationToken ct) =>
        await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Sku == sku, ct)
        ?? throw new ApiFault(422, "UnknownProduct", $"Ürün kataloğunda {sku} bulunamadı.", field: "sku");
}

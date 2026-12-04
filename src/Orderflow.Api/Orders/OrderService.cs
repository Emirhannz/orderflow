using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Orderflow.Data;
using Orderflow.Dispatches;

namespace Orderflow.Orders;

public sealed class OrderService(OrderflowDb db, OrderTransitions transitions, TimeProvider clock, WarehouseSettings warehouse)
{
    public async Task<(Guid Id, bool Created)> Intake(
        Channel channel, string? orderNumber, IEnumerable<(string? Sku, int Quantity)> rawLines, CancellationToken ct)
    {
        var number = Input.Required(orderNumber, "externalOrderId", 64);
        var lines = rawLines.Select(l => new IntakeLine(Input.Sku(l.Sku), Input.Quantity(l.Quantity)))
            .OrderBy(l => l.Sku, StringComparer.Ordinal).ToArray();
        if (lines.Length is < 1 or > 100)
            throw ApiFault.Invalid("lines", "Siparişte 1–100 ürün satırı olmalıdır.");
        if (lines.Select(l => l.Sku).Distinct(StringComparer.Ordinal).Count() != lines.Length)
            throw ApiFault.Invalid("lines", "Bir ürün siparişte yalnızca bir satırda bulunabilir.");

        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(lines)));
        var id = Guid.NewGuid();
        var at = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var inserted = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO orders ("Id", "Channel", "ExternalOrderId", "Fingerprint", "State", "CreatedAt", "UpdatedAt")
            VALUES ({id}, {channel.ToString()}, {number}, {fingerprint}, {"WaitingStock"}, {at}, {at})
            ON CONFLICT ("Channel", "ExternalOrderId") DO NOTHING
            """, ct);

        if (inserted == 0)
        {
            var existing = await db.Orders.AsNoTracking().SingleAsync(
                o => o.Channel == channel && o.ExternalOrderId == number, ct);
            if (existing.Fingerprint != fingerprint)
                throw new ApiFault(409, "OrderContentConflict", "Bu kanal ve sipariş numarası başka bir içerikle kayıtlı.");
            await transaction.CommitAsync(ct);
            return (existing.Id, false);
        }

        var order = await db.Orders.SingleAsync(o => o.Id == id, ct);
        var skus = lines.Select(l => l.Sku).ToArray();
        var products = await db.Products.AsNoTracking().Where(p => skus.Contains(p.Sku))
            .ToDictionaryAsync(p => p.Sku, ct);
        foreach (var line in lines)
        {
            if (!products.TryGetValue(line.Sku, out var product))
                throw new ApiFault(422, "UnknownProduct", $"Ürün kataloğunda {line.Sku} bulunamadı.", field: "sku");
            var newLine = new OrderLine { Id = Guid.NewGuid(), OrderId = id, ProductId = product.Id, Quantity = line.Quantity };
            order.Lines.Add(newLine);
            db.Lines.Add(newLine);
        }

        var actor = channel == Channel.Web ? "Web kanalı" : "Pazaryeri kanalı";
        transitions.Event(id, "Received", actor, "Sipariş alındı.");
        await transitions.Assess(order, actor, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (id, true);
    }

    public async Task Apply(Guid id, string action, string actor, string? reason, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var order = await transitions.LockOrder(id, ct);
        switch (action)
        {
            case "reserve":
                if (order.State == OrderState.Reserved)
                    return;
                if (order.State != OrderState.WaitingStock)
                    throw ApiFault.Transition(order.State);
                await transitions.Assess(order, actor, ct);
                break;
            case "cancel":
                if (order.State == OrderState.Cancelled)
                    return;
                if (order.State is not (OrderState.WaitingStock or OrderState.Reserved))
                    throw ApiFault.Transition(order.State);
                var note = Input.Required(reason, "reason", 240);
                if (order.State == OrderState.Reserved)
                    await transitions.ConsumeReservation(order, ship: false, actor, ct);
                transitions.SetState(order, OrderState.Cancelled, "Cancelled", actor, note);
                break;
            case "ship":
                if (order.State == OrderState.Shipped)
                    return;
                if (order.State != OrderState.Reserved)
                    throw ApiFault.Transition(order.State);
                await transitions.ConsumeReservation(order, ship: true, actor, ct);
                transitions.SetState(order, OrderState.Shipped, "Shipped", actor, "Depoda tam sevk onaylandı.");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action));
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<OrderPage> List(Channel? channel, OrderState? state, string? sku, int page, CancellationToken ct)
    {
        const int pageSize = 25;
        var query = db.Orders.AsNoTracking();
        if (channel.HasValue)
            query = query.Where(o => o.Channel == channel);
        if (state.HasValue)
            query = query.Where(o => o.State == state);
        if (!string.IsNullOrWhiteSpace(sku))
        {
            var productCode = Input.Sku(sku);
            query = query.Where(o => o.Lines.Any(l => l.Product.Sku == productCode));
        }
        var items = await query.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Skip((page - 1) * pageSize).Take(pageSize + 1)
            .Select(o => new OrderSummary(o.Id, o.Channel, o.ExternalOrderId, o.State, o.CreatedAt)).ToListAsync(ct);
        return new OrderPage(items.Take(pageSize).ToList(), page, items.Count > pageSize);
    }

    public async Task<OrderDetail> Detail(Guid id, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var order = await db.Orders.AsNoTracking().Include(o => o.Lines).ThenInclude(l => l.Product)
            .SingleOrDefaultAsync(o => o.Id == id, ct) ?? throw ApiFault.Missing("Sipariş");
        var events = await db.Events.AsNoTracking().Where(e => e.OrderId == id).OrderBy(e => e.Id)
            .Select(e => new OrderEventView(e.Kind, e.Actor, e.Message, e.At)).ToListAsync(ct);
        var lineIds = order.Lines.Select(l => l.Id).ToArray();
        var reservations = await db.Reservations.AsNoTracking().Where(r => lineIds.Contains(r.OrderLineId))
            .ToDictionaryAsync(r => r.OrderLineId, r => new ReservationView(r.Quantity, r.State), ct);
        var lines = order.Lines.OrderBy(l => l.Product.Sku).Select(l =>
            new OrderLineView(l.Product.Sku, l.Product.Name, l.Quantity, l.AvailableAtAssessment,
                l.AvailableAtAssessment is int available ? Math.Max(0, l.Quantity - available) : null,
                reservations.GetValueOrDefault(l.Id))).ToList();
        var dispatch = await db.Dispatches.AsNoTracking().SingleOrDefaultAsync(d => d.OrderId == id, ct);
        var dispatchView = dispatch is null ? null : await DispatchService.View(db, dispatch, ct);
        await transaction.CommitAsync(ct);
        return new(order.Id, order.Channel, order.ExternalOrderId, order.State, order.CreatedAt, order.AssessedAt, lines, events, warehouse.Enabled, dispatchView);
    }
}

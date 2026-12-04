using Microsoft.EntityFrameworkCore;
using Orderflow.Data;

namespace Orderflow.Orders;

public sealed class OrderTransitions(OrderflowDb db, TimeProvider clock)
{
    public async Task<Order> LockOrder(Guid id, CancellationToken ct)
    {
        var locked = await db.Orders.FromSql(
            $""" SELECT * FROM orders WHERE "Id" = {id} FOR UPDATE """).ToListAsync(ct);
        var order = locked.SingleOrDefault() ?? throw ApiFault.Missing("Sipariş");
        await db.Entry(order).Collection(o => o.Lines).LoadAsync(ct);
        return order;
    }

    public async Task<Dictionary<Guid, StockBalance>> LockStock(Guid[] ids, CancellationToken ct)
    {
        var stock = await db.Stock.FromSql(
            $""" SELECT * FROM stock_balances WHERE "ProductId" = ANY({ids}) ORDER BY "ProductId" FOR UPDATE """)
            .ToListAsync(ct);
        return stock.ToDictionary(s => s.ProductId);
    }

    public async Task Assess(Order order, string actor, CancellationToken ct)
    {
        var stock = await LockStock(order.Lines.Select(l => l.ProductId).ToArray(), ct);
        order.AssessedAt = clock.GetUtcNow();
        foreach (var line in order.Lines)
            line.AvailableAtAssessment = stock[line.ProductId].Available;

        if (order.Lines.Any(line => line.AvailableAtAssessment < line.Quantity))
        {
            SetState(order, OrderState.WaitingStock, "WaitingStock", actor, "Siparişin tamamı için yeterli stok yok.");
            return;
        }

        foreach (var line in order.Lines)
        {
            stock[line.ProductId].Reserved += line.Quantity;
            db.Reservations.Add(new Reservation
            {
                OrderLineId = line.Id, Quantity = line.Quantity, State = ReservationState.Active
            });
            Movement(line.ProductId, order.Id, null, "Reserve", 0, line.Quantity, actor);
        }
        SetState(order, OrderState.Reserved, "Reserved", actor, "Siparişin tüm ürünlerine stok ayrıldı.");
    }

    public async Task ConsumeReservation(Order order, bool ship, string actor, CancellationToken ct)
    {
        var ids = order.Lines.Select(l => l.Id).ToArray();
        var reservations = await db.Reservations.Where(r => ids.Contains(r.OrderLineId))
            .ToDictionaryAsync(r => r.OrderLineId, ct);
        var stock = await LockStock(order.Lines.Select(l => l.ProductId).ToArray(), ct);
        foreach (var line in order.Lines)
        {
            var reservation = reservations[line.Id];
            if (reservation.State != ReservationState.Active)
                throw new InvalidOperationException("Expected an active reservation under the order lock.");
            var balance = stock[line.ProductId];
            balance.Reserved -= reservation.Quantity;
            if (ship)
                balance.Physical -= reservation.Quantity;
            reservation.State = ship ? ReservationState.Shipped : ReservationState.Released;
            Movement(line.ProductId, order.Id, null, ship ? "Ship" : "Release",
                ship ? -reservation.Quantity : 0, -reservation.Quantity, actor);
        }
    }

    public void SetState(Order order, OrderState state, string kind, string actor, string message)
    {
        order.State = state;
        order.UpdatedAt = clock.GetUtcNow();
        Event(order.Id, kind, actor, message);
    }

    public void Event(Guid orderId, string kind, string actor, string message) => db.Events.Add(new OrderEvent
    {
        OrderId = orderId, Kind = kind, Actor = actor, Message = message, At = clock.GetUtcNow()
    });

    public void Movement(Guid productId, Guid? orderId, string? reference, string kind, int physical, int reserved, string actor)
        => db.Movements.Add(new StockMovement
        {
            Id = Guid.NewGuid(), ProductId = productId, OrderId = orderId, ReceiptReference = reference,
            Kind = kind, PhysicalDelta = physical, ReservedDelta = reserved, Actor = actor, At = clock.GetUtcNow()
        });
}

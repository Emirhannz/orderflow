using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Orderflow.Data;
using Orderflow.Orders;
using Orderflow.WarehouseContract;

namespace Orderflow.Dispatches;

public sealed class DispatchService(
    OrderflowDb db, OrderTransitions transitions, TimeProvider clock, WarehouseSettings settings)
{
    public async Task<Guid> Start(Guid orderId, string actor, CancellationToken ct)
    {
        if (!settings.Enabled)
            throw new ApiFault(409, "WarehouseDisabled", "Depo bağlantısı etkin değil.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var order = await transitions.LockOrder(orderId, ct);
        var current = await db.Dispatches.AsNoTracking().SingleOrDefaultAsync(d => d.OrderId == orderId, ct);
        if (current is not null)
            return current.Id;
        if (order.State != OrderState.Reserved)
            throw ApiFault.Transition(order.State);

        var productIds = order.Lines.Select(l => l.ProductId).ToArray();
        var skus = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Sku, ct);
        var items = order.Lines.Select(l => new DispatchItem(skus[l.ProductId], l.Quantity))
            .OrderBy(l => l.Sku, StringComparer.Ordinal).ToArray();
        var dispatch = new Dispatch
        {
            Id = Guid.NewGuid(), OrderId = orderId,
            Payload = JsonSerializer.Serialize(new WarehouseRequest(orderId, items), JsonSerializerOptions.Web),
            State = DispatchState.Pending
        };
        db.Dispatches.Add(dispatch);
        db.DispatchJobs.Add(new DispatchJob { DispatchId = dispatch.Id, AvailableAt = clock.GetUtcNow() });
        transitions.SetState(order, OrderState.DispatchPending, "DispatchQueued", actor, "Sevk isteği depo kuyruğuna alındı.");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return dispatch.Id;
    }

    public async Task Retry(Guid dispatchId, string actor, CancellationToken ct)
    {
        if (!settings.Enabled)
            throw new ApiFault(409, "WarehouseDisabled", "Depo bağlantısı etkin değil.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var orderId = await db.Dispatches.Where(d => d.Id == dispatchId).Select(d => (Guid?)d.OrderId)
            .SingleOrDefaultAsync(ct) ?? throw ApiFault.Missing("Gönderim");
        var order = await transitions.LockOrder(orderId, ct);
        var job = await LockJob(dispatchId, ct);
        var dispatch = await db.Dispatches.SingleAsync(d => d.Id == dispatchId, ct);
        if (dispatch.State != DispatchState.NeedsReview)
            throw new ApiFault(409, "DispatchNotInReview", "Yalnızca incelemedeki gönderimler yeniden denenebilir.", order.State);

        dispatch.State = DispatchState.Pending;
        job.Active = true;
        job.AvailableAt = clock.GetUtcNow();
        job.Failures = 0;
        transitions.Event(orderId, "DispatchRequeued", actor, "Gönderim aynı referansla yeniden sıraya alındı.");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<DispatchView> Detail(Guid dispatchId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var dispatch = await db.Dispatches.AsNoTracking().SingleOrDefaultAsync(d => d.Id == dispatchId, ct)
            ?? throw ApiFault.Missing("Gönderim");
        var view = await View(db, dispatch, ct);
        await transaction.CommitAsync(ct);
        return view;
    }

    internal static async Task<DispatchView> View(OrderflowDb db, Dispatch dispatch, CancellationToken ct)
    {
        var job = await db.DispatchJobs.AsNoTracking().SingleAsync(j => j.DispatchId == dispatch.Id, ct);
        var attempts = await db.DispatchAttempts.AsNoTracking().Where(a => a.DispatchId == dispatch.Id)
            .OrderByDescending(a => a.StartedAt).ThenByDescending(a => a.Id).Take(50)
            .Select(a => new DispatchAttemptView(a.StartedAt, a.FinishedAt, a.Result)).ToListAsync(ct);
        return new(dispatch.Id, dispatch.OrderId, dispatch.State, dispatch.WarehouseReference, dispatch.ShippedAt,
            dispatch.LastResult, job.Active && job.LeaseToken is null ? job.AvailableAt : null, attempts);
    }

    internal async Task<DispatchJob> LockJob(Guid id, CancellationToken ct)
    {
        var jobs = await db.DispatchJobs.FromSql(
            $""" SELECT * FROM dispatch_jobs WHERE "DispatchId" = {id} FOR UPDATE """).ToListAsync(ct);
        return jobs.Single();
    }
}

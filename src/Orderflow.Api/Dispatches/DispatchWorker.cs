using System.Data;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Orderflow.Data;
using Orderflow.Orders;
using Orderflow.WarehouseContract;

namespace Orderflow.Dispatches;

internal sealed record LeasedDispatch(Guid DispatchId, Guid OrderId, Guid LeaseToken, string Payload);
internal sealed record DeliveryResult(WarehouseReceipt? Receipt, string Code, bool Retryable);

internal sealed class DispatchWorker(
    IServiceScopeFactory scopes, IHttpClientFactory clients, WarehouseSettings settings, ILogger<DispatchWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Enabled)
            return;
        using var client = clients.CreateClient("warehouse");
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                LeasedDispatch? leased;
                await using (var scope = scopes.CreateAsyncScope())
                    leased = await scope.ServiceProvider.GetRequiredService<DispatchQueue>().Claim(stoppingToken);
                if (leased is not null)
                {
                    var result = await Deliver(client, leased, stoppingToken);
                    await using var scope = scopes.CreateAsyncScope();
                    var applied = await scope.ServiceProvider.GetRequiredService<DispatchQueue>().Finish(leased, result, stoppingToken);
                    logger.LogInformation("Warehouse dispatch {DispatchId} for order {OrderId} returned {Result}; applied={Applied}",
                        leased.DispatchId, leased.OrderId, result.Code, applied);
                    continue;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Dispatch processing was interrupted; leased work becomes eligible again.");
            }
            try { await Task.Delay(250, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
        }
    }

    private static async Task<DeliveryResult> Deliver(HttpClient client, LeasedDispatch job, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, $"api/v1/dispatches/{job.DispatchId}")
            {
                Content = new StringContent(job.Payload, Encoding.UTF8, "application/json")
            };
            using var response = await client.SendAsync(request, ct);
            var status = (int)response.StatusCode;
            if (status is not (200 or 201))
                return new(null, $"HTTP{status}", status >= 500);
            var receipt = await response.Content.ReadFromJsonAsync<WarehouseReceipt>(ct);
            if (receipt is null || receipt.DispatchId != job.DispatchId || receipt.Status != "Shipped" ||
                receipt.ShippedAt == default || string.IsNullOrWhiteSpace(receipt.WarehouseReference) ||
                receipt.WarehouseReference.Length > 80)
                return new(null, "InvalidReceipt", false);
            return new(receipt, "Confirmed", false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(null, "Timeout", true); }
        catch (HttpRequestException) { return new(null, "Network", true); }
        catch (JsonException) { return new(null, "InvalidReceipt", false); }
        catch (NotSupportedException) { return new(null, "InvalidReceipt", false); }
    }
}

internal sealed class DispatchQueue(
    OrderflowDb db, DispatchService service, OrderTransitions transitions, TimeProvider clock, WarehouseSettings settings)
{
    public async Task<LeasedDispatch?> Claim(CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var now = clock.GetUtcNow();
        var available = await db.DispatchJobs.FromSql($"""
            SELECT * FROM dispatch_jobs
            WHERE "Active" AND "AvailableAt" <= {now} AND ("LeaseUntil" IS NULL OR "LeaseUntil" <= {now})
            ORDER BY "AvailableAt", "DispatchId" LIMIT 1 FOR UPDATE SKIP LOCKED
            """).ToListAsync(ct);
        var job = available.SingleOrDefault();
        if (job is null)
            return null;

        if (job.LeaseToken is Guid previous)
        {
            var abandoned = await db.DispatchAttempts.SingleAsync(a => a.Id == previous, ct);
            abandoned.Result = "LeaseExpired";
            abandoned.FinishedAt = now;
        }

        var dispatch = await db.Dispatches.AsNoTracking().SingleAsync(d => d.Id == job.DispatchId, ct);
        var token = Guid.NewGuid();
        job.LeaseToken = token;
        job.LeaseUntil = now.AddMilliseconds(settings.LeaseMs);
        db.DispatchAttempts.Add(new DispatchAttempt { Id = token, DispatchId = job.DispatchId, StartedAt = now });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(dispatch.Id, dispatch.OrderId, token, dispatch.Payload);
    }

    public async Task<bool> Finish(LeasedDispatch claimed, DeliveryResult result, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var order = await transitions.LockOrder(claimed.OrderId, ct);
        var job = await service.LockJob(claimed.DispatchId, ct);
        var now = clock.GetUtcNow();
        if (!job.Active || job.LeaseToken != claimed.LeaseToken || job.LeaseUntil <= now)
            return false;
        var dispatch = await db.Dispatches.SingleAsync(d => d.Id == claimed.DispatchId, ct);
        var attempt = await db.DispatchAttempts.SingleAsync(a => a.Id == claimed.LeaseToken, ct);
        attempt.Result = result.Code;
        attempt.FinishedAt = now;
        dispatch.LastResult = result.Code;
        job.LeaseToken = null;
        job.LeaseUntil = null;

        if (result.Receipt is { } receipt)
        {
            if (order.State != OrderState.DispatchPending)
                throw new InvalidOperationException("Warehouse confirmation requires a pending order.");
            await transitions.ConsumeReservation(order, ship: true, "Depo entegrasyonu", ct);
            transitions.SetState(order, OrderState.Shipped, "Shipped", "Depo entegrasyonu", "Sevk depo tarafından doğrulandı.");
            dispatch.State = DispatchState.Completed;
            dispatch.WarehouseReference = receipt.WarehouseReference;
            dispatch.ShippedAt = receipt.ShippedAt.ToUniversalTime();
            job.Active = false;
        }
        else
        {
            job.Failures++;
            if (result.Retryable && job.Failures <= 2)
            {
                job.AvailableAt = now.AddSeconds(job.Failures == 1 ? 2 : 8);
                transitions.Event(order.Id, "DispatchRetry", "Depo entegrasyonu", "Yanıt alınamadı. Aynı referansla tekrar denenecek.");
            }
            else
            {
                job.Active = false;
                dispatch.State = DispatchState.NeedsReview;
                transitions.Event(order.Id, "DispatchReview", "Depo entegrasyonu", "Gönderim inceleme bekliyor. Rezervasyon korunuyor.");
            }
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}

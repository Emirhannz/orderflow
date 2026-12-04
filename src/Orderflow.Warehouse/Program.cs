using System.Security.Cryptography;
using System.Text;
using Npgsql;
using Orderflow.Warehouse;
using Orderflow.WarehouseContract;

var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("Warehouse")
    ?? throw new InvalidOperationException("ConnectionStrings:Warehouse is required.");
var key = builder.Configuration["Warehouse:Key"];
if (string.IsNullOrWhiteSpace(key))
    throw new InvalidOperationException("Warehouse:Key is required.");
var secret = Encoding.UTF8.GetBytes(key);
var firstReplyDelay = builder.Configuration.GetValue("Simulator:FirstReplyDelayMs", 0);
if (firstReplyDelay is < 0 or > 30_000)
    throw new InvalidOperationException("Simulator:FirstReplyDelayMs must be between 0 and 30000.");

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connection));
builder.Services.AddSingleton<WarehouseStore>();
var app = builder.Build();
var store = app.Services.GetRequiredService<WarehouseStore>();
await store.Initialize(app.Lifetime.ApplicationStopping);
app.MapGet("/health", () => Results.Ok("Ready"));

var api = app.MapGroup("/api/v1/dispatches").AddEndpointFilter(async (context, next) =>
{
    var supplied = context.HttpContext.Request.Headers["X-Warehouse-Key"].ToString();
    if (!CryptographicOperations.FixedTimeEquals(secret, Encoding.UTF8.GetBytes(supplied)))
        return Results.Unauthorized();
    return await next(context);
});
api.MapPut("/{id:guid}", async (Guid id, WarehouseRequest request, CancellationToken ct) =>
{
    if (id == Guid.Empty || request.OrderId == Guid.Empty || request.Lines is not { Length: > 0 and <= 100 } ||
        request.Lines.Any(l => l is null || string.IsNullOrWhiteSpace(l.Sku) || l.Sku.Length > 32 || l.Quantity <= 0) ||
        request.Lines.Select(l => l.Sku).Distinct(StringComparer.Ordinal).Count() != request.Lines.Length)
        return Results.BadRequest(new { code = "InvalidDispatch" });

    var result = await store.Accept(id, request, ct);
    if (result is null)
        return Results.Conflict(new { code = "DispatchContentConflict" });
    if (result.Value.Created && firstReplyDelay > 0)
        await Task.Delay(firstReplyDelay, ct);
    return result.Value.Created ? Results.Created($"/api/v1/dispatches/{id}", result.Value.Receipt) : Results.Ok(result.Value.Receipt);
});
api.MapGet("/{id:guid}", async (Guid id, CancellationToken ct) =>
    await store.Get(id, ct) is { } receipt ? Results.Ok(receipt) : Results.NotFound());
app.Run();

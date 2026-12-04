using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Orderflow.Data;

namespace Orderflow.Orders;

[ApiController, Authorize, Route("api/v1/orders")]
public sealed class OrdersController(OrderService orders) : ControllerBase
{
    [HttpGet]
    public Task<OrderPage> List(Channel? channel, OrderState? state, string? sku,
        [Range(1, 10000)] int page = 1, CancellationToken ct = default) => orders.List(channel, state, sku, page, ct);

    [HttpGet("{id:guid}")]
    public Task<OrderDetail> Get(Guid id, CancellationToken ct) => orders.Detail(id, ct);

    [HttpPost("{id:guid}/reserve")]
    public Task<OrderDetail> Reserve(Guid id, CancellationToken ct) => Apply(id, "reserve", null, ct);

    [HttpPost("{id:guid}/cancel")]
    public Task<OrderDetail> Cancel(Guid id, CancelOrder request, CancellationToken ct) => Apply(id, "cancel", request.Reason, ct);

    [HttpPost("{id:guid}/ship")]
    public Task<OrderDetail> Ship(Guid id, CancellationToken ct) => Apply(id, "ship", null, ct);

    private async Task<OrderDetail> Apply(Guid id, string action, string? reason, CancellationToken ct)
    {
        await orders.Apply(id, action, User.Identity!.Name!, reason, ct);
        return await orders.Detail(id, ct);
    }
}

[ApiController, AllowAnonymous, IgnoreAntiforgeryToken, Route("api/v1/intake")]
public sealed class IntakeController(IConfiguration configuration, OrderService orders) : ControllerBase
{
    [HttpPost("web/orders")]
    [RequestSizeLimit(64 * 1024)]
    public Task<ActionResult<OrderDetail>> Web(WebOrder request, CancellationToken ct) =>
        Receive(Channel.Web, request.OrderNumber, request.Lines?.Select(l => (l?.Sku, l?.Quantity ?? 0)) ?? [], ct);

    [HttpPost("marketplace/orders")]
    [RequestSizeLimit(64 * 1024)]
    public Task<ActionResult<OrderDetail>> Marketplace(MarketplaceOrder request, CancellationToken ct) =>
        Receive(Channel.Marketplace, request.OrderId, request.Items?.Select(l => (l?.MerchantSku, l?.Units ?? 0)) ?? [], ct);

    private async Task<ActionResult<OrderDetail>> Receive(
        Channel channel, string? orderNumber, IEnumerable<(string? Sku, int Quantity)> lines, CancellationToken ct)
    {
        var key = configuration[$"Intake:{channel}Key"];
        var supplied = Request.Headers["X-Channel-Key"].ToString();
        if (string.IsNullOrWhiteSpace(key) || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(supplied)))
            return Unauthorized();

        var result = await orders.Intake(channel, orderNumber, lines, ct);
        var detail = await orders.Detail(result.Id, ct);
        if (result.Created)
            return CreatedAtAction(nameof(OrdersController.Get), "Orders", new { id = detail.Id }, detail);
        return Ok(detail);
    }
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Orderflow.Dispatches;

[ApiController, Authorize, Route("api/v1")]
public sealed class DispatchController(DispatchService dispatch) : ControllerBase
{
    [HttpPost("orders/{orderId:guid}/dispatch")]
    public async Task<ActionResult<DispatchView>> Start(Guid orderId, CancellationToken ct)
    {
        var id = await dispatch.Start(orderId, User.Identity!.Name!, ct);
        var result = await dispatch.Detail(id, ct);
        return result.State == DispatchState.Completed ? Ok(result) : AcceptedAtAction(nameof(Detail), new { id }, result);
    }

    [HttpGet("dispatches/{id:guid}")]
    public Task<DispatchView> Detail(Guid id, CancellationToken ct) => dispatch.Detail(id, ct);

    [HttpPost("dispatches/{id:guid}/retry")]
    public async Task<ActionResult<DispatchView>> Retry(Guid id, CancellationToken ct)
    {
        await dispatch.Retry(id, User.Identity!.Name!, ct);
        return AcceptedAtAction(nameof(Detail), new { id }, await dispatch.Detail(id, ct));
    }
}

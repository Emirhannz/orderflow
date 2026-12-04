using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Orderflow.Data;

namespace Orderflow;

internal sealed class ApiFault(
    int status, string code, string detail, OrderState? state = null, string? field = null) : Exception(detail)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public OrderState? State { get; } = state;
    public string? Field { get; } = field;

    public static ApiFault Invalid(string field, string detail) => new(400, "InvalidInput", detail, field: field);
    public static ApiFault Missing(string resource) => new(404, "NotFound", $"{resource} bulunamadı.");
    public static ApiFault Transition(OrderState state) => new(
        409, "InvalidTransition", "Siparişin durumu bu işleme izin vermiyor.", state);
}

internal sealed class ApiFaultHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not ApiFault fault)
            return false;

        context.Response.StatusCode = fault.Status;
        var problem = new ProblemDetails { Status = fault.Status, Title = fault.Code, Detail = fault.Message };
        problem.Extensions["code"] = fault.Code;
        if (fault.Field is not null)
            problem.Extensions["field"] = fault.Field;
        if (fault.State is not null)
            problem.Extensions["currentState"] = fault.State.ToString();

        await problems.WriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });
        return true;
    }
}

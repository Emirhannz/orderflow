using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Orderflow;
using Orderflow.Data;
using Orderflow.Dispatches;
using Orderflow.Inventory;
using Orderflow.Orders;
using Orderflow.Sessions;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<OrderflowDb>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<IConfiguration>().GetConnectionString("Orderflow")
        ?? throw new InvalidOperationException("ConnectionStrings:Orderflow is required.")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<DemoOperator>();
builder.Services.AddScoped<OrderTransitions>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<InventoryService>();
var warehouse = builder.Configuration.GetSection("Warehouse").Get<WarehouseSettings>() ?? new();
warehouse.Validate();
builder.Services.AddSingleton(warehouse);
builder.Services.AddScoped<DispatchService>();
builder.Services.AddScoped<DispatchQueue>();
if (warehouse.Enabled)
{
    builder.Services.AddHttpClient("warehouse", client =>
    {
        client.BaseAddress = new Uri(warehouse.BaseUrl!);
        client.Timeout = TimeSpan.FromMilliseconds(warehouse.TimeoutMs);
        client.DefaultRequestHeaders.Add("X-Warehouse-Key", warehouse.Key!);
    }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
        .RedactLoggedHeaders(["X-Warehouse-Key"]);
    builder.Services.AddHostedService<DispatchWorker>();
}
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiFaultHandler>();
builder.Services.AddControllersWithViews(options => options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()))
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(
        new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false)));
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealth>("postgres");
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-Orderflow-XSRF";
    options.Cookie.Name = "orderflow.antiforgery";
    options.Cookie.Path = "/";
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "orderflow.session";
    options.Cookie.Path = "/";
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/api/health");
app.MapOpenApi();

_ = app.Services.GetRequiredService<DemoOperator>();
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<OrderflowDb>().Database.MigrateAsync();
}
app.Run();

public partial class Program;

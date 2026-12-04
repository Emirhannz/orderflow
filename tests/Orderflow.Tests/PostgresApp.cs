using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Orderflow.Tests;

internal sealed class TestDatabase : IAsyncDisposable
{
    private readonly string adminConnection;
    private readonly string name;
    public string ConnectionString { get; }

    private TestDatabase(string server)
    {
        var builder = new NpgsqlConnectionStringBuilder(server) { Database = "postgres", Pooling = false };
        adminConnection = builder.ConnectionString;
        name = $"orderflow_test_{Guid.NewGuid():N}";
        builder.Database = name;
        builder.Pooling = true;
        ConnectionString = builder.ConnectionString;
    }

    public static async Task<TestDatabase> Create()
    {
        var server = Environment.GetEnvironmentVariable("ORDERFLOW_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set ORDERFLOW_TEST_CONNECTION to a PostgreSQL test server with CREATEDB.");
        var database = new TestDatabase(server);
        await database.ExecuteAdmin($"CREATE DATABASE {database.name}");
        return database;
    }

    private async Task ExecuteAdmin(string sql)
    {
        await using var connection = new NpgsqlConnection(adminConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync() => await ExecuteAdmin($"DROP DATABASE {name} WITH (FORCE)");
}

internal sealed class PostgresApp : IAsyncDisposable
{
    public const string Password = "integration-operator";
    public const string Key = "integration-channel";
    private readonly TestDatabase db;
    private readonly WebApplicationFactory<Program> factory;
    public HttpClient Client { get; }

    private PostgresApp(TestDatabase db)
    {
        this.db = db;
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseContentRoot(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/Orderflow.Api")))
                .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Orderflow"] = db.ConnectionString,
                    ["Operator:Password"] = Password,
                    ["Intake:WebKey"] = Key,
                    ["Intake:MarketplaceKey"] = Key + "-marketplace",
                    ["Logging:LogLevel:Default"] = "Warning",
                })));
        Client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public static async Task<PostgresApp> Create()
    {
        var db = await TestDatabase.Create();
        try { return new(db); }
        catch { await db.DisposeAsync(); throw; }
    }

    public async Task Login()
    {
        await Token();
        using var login = await Client.PostAsJsonAsync("/api/v1/session/login", new { username = "operator", password = Password });
        login.EnsureSuccessStatusCode();
        await Token();
    }

    private async Task Token()
    {
        using var response = await Client.GetAsync("/api/v1/session/csrf");
        response.EnsureSuccessStatusCode();
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("Orderflow-XSRF="));
        var value = cookie.Split(';', 2)[0]["Orderflow-XSRF=".Length..];
        Client.DefaultRequestHeaders.Remove("X-Orderflow-XSRF");
        Client.DefaultRequestHeaders.Add("X-Orderflow-XSRF", value);
    }

    public Task<HttpResponseMessage> Submit(string number, int quantity, bool marketplace = false, string sku = "UCL-10") =>
        marketplace
            ? Send("marketplace", new { orderId = number, items = new[] { new { merchantSku = sku, units = quantity } } })
            : Send("web", new { orderNumber = number, lines = new[] { new { sku, quantity } } });

    public async Task<HttpResponseMessage> Send(string channel, object payload)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/intake/" + channel + "/orders")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("X-Channel-Key", channel == "web" ? Key : Key + "-marketplace");
        return await Client.SendAsync(request);
    }

    public async Task<JsonElement> Stock(string sku)
    {
        var data = await Client.GetFromJsonAsync<JsonElement>("/api/v1/inventory");
        return data.EnumerateArray().Single(s => s.GetProperty("sku").GetString() == sku);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await factory.DisposeAsync();
        await db.DisposeAsync();
    }
}

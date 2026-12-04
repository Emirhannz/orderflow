using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Orderflow.Tests;

public sealed class StockFlowTests
{
    [Fact]
    public async Task CompetingChannelsThenCancelAndShip()
    {
        await using var app = await PostgresApp.Create();
        await app.Login();
        var results = await Task.WhenAll(app.Submit("WEB-7", 7), app.Submit("MP-6", 6, marketplace: true));
        Assert.All(results, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var orders = await Task.WhenAll(results.Select(Read));
        var winner = Assert.Single(orders, order => State(order) == "Reserved");
        var waiting = Assert.Single(orders, order => State(order) == "WaitingStock");
        var winnerQuantity = Quantity(winner);
        var reservation = winner.GetProperty("lines")[0].GetProperty("reservation");
        Assert.Equal("Active", reservation.GetProperty("state").GetString());
        Assert.Equal(winnerQuantity, reservation.GetProperty("quantity").GetInt32());
        var waitingQuantity = Quantity(waiting);
        var shortage = waiting.GetProperty("lines")[0].GetProperty("shortage").GetInt32();
        Assert.Equal(3, shortage);
        Assert.Equal(winnerQuantity, (await app.Stock("UCL-10")).GetProperty("reserved").GetInt32());

        var repeated = await app.Submit(waiting.GetProperty("externalOrderId").GetString()!, waitingQuantity,
            marketplace: waiting.GetProperty("channel").GetString() == "Marketplace");
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        Assert.Equal(Id(waiting), Id(await Read(repeated)));
        Assert.Equal("Cancelled", State(await Read(await app.Client.PostAsJsonAsync(
            $"/api/v1/orders/{Id(winner)}/cancel", new { reason = "Müşteri iptal etti." }))));
        Assert.Equal("Reserved", State(await Read(await app.Client.PostAsJsonAsync($"/api/v1/orders/{Id(waiting)}/reserve", new { }))));
        Assert.Equal("Shipped", State(await Read(await app.Client.PostAsJsonAsync($"/api/v1/orders/{Id(waiting)}/ship", new { }))));
        var stock = await app.Stock("UCL-10");
        Assert.Equal(10 - waitingQuantity, stock.GetProperty("physical").GetInt32());
        Assert.Equal(0, stock.GetProperty("reserved").GetInt32());
    }

    [Fact]
    public async Task ConcurrentDuplicatesAndPartialStockDoNotWriteExtraReservations()
    {
        await using var app = await PostgresApp.Create();
        await app.Login();
        var duplicate = await Task.WhenAll(app.Submit("REPLAY", 2), app.Submit("REPLAY", 2));
        Assert.Single(duplicate, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Single(duplicate, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Equal(Id(await Read(duplicate[0])), Id(await Read(duplicate[1])));
        var conflict = await app.Submit("REPLAY", 3);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal("OrderContentConflict", (await conflict.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var multi = await app.Send("web", new
        {
            orderNumber = "MULTI",
            lines = new[] { new { sku = "UCL-10", quantity = 2 }, new { sku = "GZL-20", quantity = 1 } }
        });
        Assert.Equal("WaitingStock", State(await Read(multi)));
        Assert.Equal(2, (await app.Stock("UCL-10")).GetProperty("reserved").GetInt32());
        Assert.Equal(0, (await app.Stock("GZL-20")).GetProperty("reserved").GetInt32());

        var bad = await app.Submit("UNKNOWN", 1, sku: "YOK");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await app.Submit("UNKNOWN", 1)).StatusCode);
    }

    [Fact]
    public async Task CancelAndShipRaceLeavesOneTerminalMovement()
    {
        await using var app = await PostgresApp.Create();
        await app.Login();
        var id = Id(await Read(await app.Submit("TERMINAL", 2)));
        var url = $"/api/v1/orders/{id}";
        var result = await Task.WhenAll(
            app.Client.PostAsJsonAsync(url + "/cancel", new { reason = "Sipariş iptal edildi." }),
            app.Client.PostAsJsonAsync(url + "/ship", new { }));
        Assert.Single(result, response => response.StatusCode == HttpStatusCode.Conflict);
        var success = Assert.Single(result, response => response.StatusCode == HttpStatusCode.OK);
        var finalOrder = await Read(success);
        var shipped = State(finalOrder) == "Shipped";
        var replay = shipped
            ? await app.Client.PostAsJsonAsync(url + "/ship", new { })
            : await app.Client.PostAsJsonAsync(url + "/cancel", new { reason = "Yeni gerekçe" });
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var movements = await app.Client.GetFromJsonAsync<JsonElement>("/api/v1/inventory/UCL-10/movements");
        var terminal = Assert.Single(movements.EnumerateArray(), m =>
            m.GetProperty("kind").GetString() is "Ship" or "Release");
        Assert.Equal(-2, terminal.GetProperty("reservedDelta").GetInt32());
        var stock = await app.Stock("UCL-10");
        Assert.Equal(shipped ? 8 : 10, stock.GetProperty("physical").GetInt32());
        Assert.Equal(0, stock.GetProperty("reserved").GetInt32());
    }

    [Fact]
    public async Task FiftyConcurrentOrdersNeverOverReserve()
    {
        await using var app = await PostgresApp.Create();
        var results = await Task.WhenAll(Enumerable.Range(1, 50).Select(i => app.Submit("RUSH-" + i, 1, sku: "ELV-30")));
        Assert.All(results, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var orders = await Task.WhenAll(results.Select(Read));
        Assert.Equal(20, orders.Count(o => State(o) == "Reserved"));
        Assert.Equal(30, orders.Count(o => State(o) == "WaitingStock"));
        await app.Login();
        var stock = await app.Stock("ELV-30");
        Assert.Equal(20, stock.GetProperty("reserved").GetInt32());
        Assert.Equal(0, stock.GetProperty("available").GetInt32());
    }

    [Fact]
    public async Task ReceiptReplaysAndCsrfAreChecked()
    {
        await using var app = await PostgresApp.Create();
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client.GetAsync("/api/v1/inventory")).StatusCode);
        await app.Login();
        var route = "/api/v1/inventory/receipts";
        var receipt = new { sku = "GZL-20", quantity = 4, reference = "RECEIPT-11" };
        Assert.Equal(HttpStatusCode.Created, (await app.Client.PostAsJsonAsync(route, receipt)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.Client.PostAsJsonAsync(route, receipt)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await app.Client.PostAsJsonAsync(route,
            new { receipt.sku, quantity = 5, receipt.reference })).StatusCode);
        app.Client.DefaultRequestHeaders.Remove("X-Orderflow-XSRF");
        Assert.Equal(HttpStatusCode.BadRequest, (await app.Client.PostAsJsonAsync(route, receipt)).StatusCode);
        Assert.Equal(4, (await app.Stock("GZL-20")).GetProperty("physical").GetInt32());
    }

    private static string State(JsonElement order) => order.GetProperty("state").GetString()!;
    private static Guid Id(JsonElement order) => order.GetProperty("id").GetGuid();
    private static int Quantity(JsonElement order) => order.GetProperty("lines")[0].GetProperty("quantity").GetInt32();

    private static async Task<JsonElement> Read(HttpResponseMessage response)
    {
        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }
    }
}

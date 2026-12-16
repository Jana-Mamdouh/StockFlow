using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.MsSql;
using Xunit;

public class ApiTests : IAsyncLifetime
{
    private readonly MsSqlContainer _sql = new MsSqlBuilder().Build();
    private WebApplicationFactory<Program> _app = null!;

    public async Task InitializeAsync()
    {
        await _sql.StartAsync();
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Db", _sql.GetConnectionString().Replace("Database=master", "Database=ApiTests"));
            b.UseSetting("Jwt:Key", "test-only-key-that-is-at-least-32-characters");
            b.UseSetting("Seed:AdminEmail", "admin@test.local");
            b.UseSetting("Seed:AdminPassword", "Test_Admin_1!");
        });
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        await _sql.DisposeAsync();
    }

    private async Task<HttpClient> Login(string email, string password)
    {
        var client = _app.CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        res.EnsureSuccessStatusCode();
        var token = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<int> Id(HttpResponseMessage res)
    {
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task Roles_and_idempotency_are_enforced()
    {
        var anonymous = _app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/products")).StatusCode);

        var creds = new { email = "sales@test.local", password = "Test_Sales_1!" };
        (await anonymous.PostAsJsonAsync("/api/auth/register", creds)).EnsureSuccessStatusCode();
        var sales = await Login(creds.email, creds.password);
        var product = new { sku = "A1", name = "Keyboard", price = 100 };
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.PostAsJsonAsync("/api/products", product)).StatusCode);

        var admin = await Login("admin@test.local", "Test_Admin_1!");
        var productId = await Id(await admin.PostAsJsonAsync("/api/products", product));
        (await admin.PostAsJsonAsync($"/api/products/{productId}/receive", new { quantity = 10 })).EnsureSuccessStatusCode();

        sales.DefaultRequestHeaders.Add("Idempotency-Key", "same-key");
        var order = new { lines = new[] { new { productId, quantity = 2 } } };
        var first = await Id(await sales.PostAsJsonAsync("/api/orders", order));
        var second = await Id(await sales.PostAsJsonAsync("/api/orders", order));
        Assert.Equal(first, second);

        var mismatch = new { lines = new[] { new { productId, quantity = 1 } } };
        Assert.Equal(HttpStatusCode.BadRequest, (await sales.PostAsJsonAsync("/api/orders", mismatch)).StatusCode);

        var catalog = await admin.GetFromJsonAsync<JsonElement>("/api/products?search=Key&page=1&pageSize=1");
        Assert.Equal(1, catalog.GetProperty("total").GetInt32());
        Assert.Equal(1, catalog.GetProperty("items").GetArrayLength());
        Assert.Equal(8, catalog.GetProperty("items")[0].GetProperty("available").GetInt32());

        var dashboard = await sales.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(1, dashboard.GetProperty("pending").GetInt32());
        Assert.Equal(7, dashboard.GetProperty("activity").GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.GetAsync("/api/movements")).StatusCode);

        var movements = await admin.GetFromJsonAsync<JsonElement>("/api/movements?reason=Reserve");
        Assert.Equal(1, movements.GetProperty("total").GetInt32());
        Assert.Equal(2, movements.GetProperty("items")[0].GetProperty("reservedDelta").GetInt32());

        (await sales.PostAsJsonAsync($"/api/orders/{first}/confirm", new { })).EnsureSuccessStatusCode();
        var closed = await sales.GetFromJsonAsync<JsonElement>("/api/orders?status=Confirmed");
        Assert.Equal(1, closed.GetProperty("total").GetInt32());
        Assert.Equal(1, closed.GetProperty("items").GetArrayLength());

        var healthy = await admin.GetFromJsonAsync<JsonElement>("/api/products?stock=healthy");
        Assert.Equal(1, healthy.GetProperty("total").GetInt32());

    }
}

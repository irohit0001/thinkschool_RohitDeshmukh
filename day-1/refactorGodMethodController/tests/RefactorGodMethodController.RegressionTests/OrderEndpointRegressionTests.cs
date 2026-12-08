using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RefactorGodMethodController;

namespace RefactorGodMethodController.RegressionTests;

/// <summary>
/// Black-box regression tests for POST /api/orders. Each test asserts observable behaviour (HTTP status
/// and persisted database state) that both the original controller and the refactored endpoint are
/// expected to honour. The assertions are identical for the RED (original) and GREEN (refactored) runs.
/// </summary>
public sealed class OrderEndpointRegressionTests : IAsyncLifetime
{
    private readonly string connectionString = $"Data Source=regression-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private SqliteConnection keepAlive = null!;
    private WebApplicationFactory<Program> factory = null!;
    private HttpClient client = null!;

    public async Task InitializeAsync()
    {
        keepAlive = new SqliteConnection(connectionString);
        await keepAlive.OpenAsync();

        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<OrdersDbContext>>();
                services.RemoveAll(typeof(IDbContextOptionsConfiguration<OrdersDbContext>));
                services.AddDbContext<OrdersDbContext>(options => options.UseSqlite(connectionString));
            }));

        client = factory.CreateClient(); // starts the host; Program runs EnsureCreated on the test database
        await using var db = CreateDb();
        db.Products.Add(new Product
        {
            Id = 1, Name = "Notebook", Sku = "NB-1", Price = 10m, Stock = 5, MaxPerOrder = 20, IsActive = true
        });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await factory.DisposeAsync();
        await keepAlive.DisposeAsync();
    }

    [Fact]
    public async Task ExactStock_IsAccepted_AndStockReachesZero()
    {
        var response = await client.PostAsJsonAsync("/api/orders", ValidRequest(quantity: 5));

        Assert.True(response.IsSuccessStatusCode, await Describe(response));
        await using var db = CreateDb();
        Assert.Equal(0, await db.Products.Select(p => p.Stock).SingleAsync());
        Assert.Equal(1, await db.Orders.CountAsync());
    }

    [Fact]
    public async Task QuantityOneAboveStock_IsRejected_AndStockIsUnchanged()
    {
        var response = await client.PostAsJsonAsync("/api/orders", ValidRequest(quantity: 6));

        await using var db = CreateDb();
        Assert.Equal(0, await db.Orders.CountAsync());
        Assert.Equal(5, await db.Products.Select(p => p.Stock).SingleAsync());
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task MissingCustomer_ReturnsBadRequest_NotServerError()
    {
        var request = ValidRequest(quantity: 1);
        request.Remove("customer");

        var response = await client.PostAsJsonAsync("/api/orders", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task InvalidEmail_ReturnsValidationProblem_AndPersistsNothing()
    {
        var request = ValidRequest(quantity: 1);
        request["customer"] = new { email = "not-an-email", name = "Ada" };

        var response = await client.PostAsJsonAsync("/api/orders", request);

        await using var db = CreateDb();
        Assert.Equal(0, await db.Orders.CountAsync());
        Assert.Equal(0, await db.Customers.CountAsync());
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task PickupWithoutAddressOrToken_CreatesPayAtPickupOrder()
    {
        var request = ValidRequest(quantity: 1);
        request.Remove("address");
        request.Remove("paymentToken");
        request["shippingMethod"] = "pickup";

        var response = await client.PostAsJsonAsync("/api/orders", request);

        Assert.True(response.IsSuccessStatusCode, await Describe(response));
        await using var db = CreateDb();
        var order = await db.Orders.SingleAsync();
        Assert.Equal("pay_at_pickup", order.PaymentStatus);
        Assert.Equal(0m, order.Shipping);
    }

    [Fact]
    public async Task NewCustomer_OrderReferencesThePersistedCustomer()
    {
        var response = await client.PostAsJsonAsync("/api/orders", ValidRequest(quantity: 1));

        Assert.True(response.IsSuccessStatusCode, await Describe(response));
        await using var db = CreateDb();
        var customer = await db.Customers.SingleAsync();
        var order = await db.Orders.SingleAsync();
        Assert.NotEqual(0, customer.Id);
        Assert.Equal(customer.Id, order.CustomerId);
    }

    private OrdersDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<OrdersDbContext>().UseSqlite(connectionString).Options);

    private static Dictionary<string, object?> ValidRequest(int quantity) => new()
    {
        ["customer"] = new { email = "ada@example.com", name = "Ada" },
        ["address"] = new { line1 = "1 Main", city = "Pune", postalCode = "411045", country = "IN" },
        ["paymentToken"] = "tok_123",
        ["lines"] = new[] { new { productId = 1, quantity } }
    };

    private static async Task<string> Describe(HttpResponseMessage response) =>
        $"HTTP {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}";
}

using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RefactorGodMethodController;
using RefactorGodMethodController.Repositories;
using RefactorGodMethodController.Services;

namespace RefactorGodMethodController.Tests;

public sealed class OrderRefactorTests
{
    [Fact]
    public async Task Component_StockRejection_DoesNotPersistNewCustomer()
    {
        await using var db = CreateSqliteContext(Guid.NewGuid().ToString());
        db.Products.Add(new Product
        {
            Id = 1, Name = "Notebook", Sku = "NB-1", Price = 10m, Stock = 1, MaxPerOrder = 20, IsActive = true
        });
        await db.SaveChangesAsync();

        var result = await CreateService(new OrderRepository(db, NullLogger<OrderRepository>.Instance))
            .CreateOrderAsync(CreateRequest("rejected@example.com", 2), CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.Equal(0, await db.Customers.CountAsync());
        Assert.Equal(1, await db.Products.Select(product => product.Stock).SingleAsync());
    }

    [Fact]
    public async Task Component_SuccessfulOrder_PersistsInventoryPointsAndRelatedRows()
    {
        await using var db = CreateSqliteContext(Guid.NewGuid().ToString());
        db.Customers.Add(new Customer
        {
            Id = 1, Email = "loyal@example.com", Name = "Ada", IsActive = true, Points = 500
        });
        db.Products.Add(new Product
        {
            Id = 1, Name = "Notebook", Sku = "NB-1", Price = 10m, Stock = 5, MaxPerOrder = 20, IsActive = true
        });
        await db.SaveChangesAsync();

        var request = CreateRequest("loyal@example.com", 1);
        request.Customer!.Phone = "+15551234567";
        request.UsePoints = true;
        request.SendEmail = true;
        request.SendSms = true;
        request.SendToWarehouse = true;
        request.Priority = true;
        request.SaveCard = true;

        var result = await CreateService(new OrderRepository(db, NullLogger<OrderRepository>.Instance))
            .CreateOrderAsync(request, CancellationToken.None);

        Assert.True(result.IsValid);
        var savedOrder = await db.Orders.SingleAsync();
        Assert.Equal(500, savedOrder.PointsUsed);
        Assert.Equal(4, (await db.Products.SingleAsync()).Stock);
        Assert.Equal(-1, (await db.Inventory.SingleAsync()).Quantity);
        Assert.Equal(savedOrder.Id, (await db.Payments.SingleAsync()).OrderId);
        Assert.Equal(2, await db.Notifications.CountAsync());
        Assert.Equal(10, (await db.FulfillmentJobs.SingleAsync()).Priority);
        Assert.Equal(1, await db.SavedCards.CountAsync());
    }

    [Fact]
    public async Task Unit_StockCheck_RejectsQuantityAboveStock_ExactStockSucceeds()
    {
        var repository = CreateRepository(stock: 5);
        var service = CreateService(repository);

        var overStock = await service.CreateOrderAsync(CreateRequest("a@b.com", 6), CancellationToken.None);

        Assert.False(overStock.IsValid);
        Assert.Empty(repository.Customers);

        var exactStock = await service.CreateOrderAsync(CreateRequest("b@b.com", 5), CancellationToken.None);

        Assert.True(exactStock.IsValid);
        Assert.Equal("Notebook", Assert.Single(exactStock.Order!.Items).Name);
        Assert.Equal(-5, Assert.Single(repository.SavedWriteSets.Single().InventoryChanges).Quantity);
    }

    [Fact]
    public async Task Unit_NullCustomer_ReturnsValidationErrorWithoutCrashing()
    {
        var result = await CreateService(new FakeOrderRepository()).CreateOrderAsync(
            new CreateOrderRequest
            {
                Customer = null,
                Lines = [new OrderLineInput { ProductId = 1, Quantity = 1 }]
            },
            CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.NotNull(result.ValidationErrors);
    }

    [Fact]
    public async Task Unit_PickupWithoutAddress_CreatesPayAtPickupOrder()
    {
        var repository = CreateRepository(stock: 2);
        var request = CreateRequest("pickup@example.com", 1);
        request.Address = null;
        request.PaymentToken = null;
        request.ShippingMethod = "pickup";

        var result = await CreateService(repository).CreateOrderAsync(request, CancellationToken.None);

        Assert.True(result.IsValid);
        Assert.Equal("pay_at_pickup", result.Order!.PaymentStatus);
        Assert.Equal(0m, result.Order.Shipping);
    }

    [Fact]
    public async Task Unit_NullLine_ReturnsValidationError()
    {
        var request = CreateRequest("null-line@example.com", 1);
        request.Lines = [null];

        var result = await CreateService(new FakeOrderRepository()).CreateOrderAsync(request, CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.Contains("Lines", result.ValidationErrors!.Keys);
    }

    [Fact]
    public async Task Unit_PaymentProcessorError_ReturnsPaymentTokenValidationError()
    {
        var request = CreateRequest("payment-error@example.com", 1);
        request.PaymentToken = "error_gateway";
        var repository = CreateRepository(stock: 2);

        var result = await CreateService(repository)
            .CreateOrderAsync(request, CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.Contains("PaymentToken", result.ValidationErrors!.Keys);
        Assert.Equal(2, repository.Products[1].Stock);
    }

    // Test: validation rejects orders with negative quantity
    [Fact]
    public async Task Unit_NegativeQuantity_ReturnsValidationErrorWithoutPersistingOrder()
    {
        var repository = CreateRepository(stock: 5);
        var result = await CreateService(repository)
            .CreateOrderAsync(CreateRequest("negative-quantity@example.com", -1), CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.Contains("Lines", result.ValidationErrors!.Keys);
        Assert.Contains("quantity from 1 to 99", string.Join(" ", result.ValidationErrors["Lines"]));
        Assert.Empty(repository.Customers);
        Assert.Empty(repository.SavedWriteSets);
    }

    // Test: payment authorization strategy rejects null or missing payment details
    [Fact]
    public async Task Unit_NullPaymentDetails_ReturnsPaymentTokenValidationError()
    {
        var request = CreateRequest("null-payment@example.com", 1);
        request.PaymentToken = null;

        var result = await CreateService(new FakeOrderRepository())
            .CreateOrderAsync(request, CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.Contains("PaymentToken", result.ValidationErrors!.Keys);
    }

    // Test: payment authorization strategy rejects failed or unauthorized payment
    [Fact]
    public async Task Unit_DeclinedPayment_ReturnsPaymentTokenValidationError()
    {
        var request = CreateRequest("declined@example.com", 1);
        request.PaymentToken = "declined_card";
        var repository = CreateRepository(stock: 2);

        var result = await CreateService(repository)
            .CreateOrderAsync(request, CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.Contains("Payment declined.", result.ValidationErrors!["PaymentToken"]);
        Assert.Equal(2, repository.Products[1].Stock);
    }

    [Fact]
    public async Task Integration_WebApplicationFactory_PostOrder_ReturnsCreatedWithTypedContract()
    {
        var dbName = $"orders-{Guid.NewGuid():N}";
        await using var keepAlive = new SqliteConnection($"Data Source={dbName};Mode=Memory;Cache=Shared");
        await keepAlive.OpenAsync();

        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<OrdersDbContext>>();
                services.RemoveAll(typeof(IDbContextOptionsConfiguration<OrdersDbContext>));
                services.AddDbContext<OrdersDbContext>(options =>
                    options.UseSqlite($"Data Source={dbName};Mode=Memory;Cache=Shared"));
            });
        });

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();
        await db.Database.OpenConnectionAsync();
        db.Products.Add(new Product
        {
            Id = 1, Name = "Mouse", Sku = "MS-1", Price = 50m, Stock = 10, MaxPerOrder = 10, IsActive = true
        });
        await db.SaveChangesAsync();

        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/orders", CreateRequest("user@example.com", 2));
        var body = await response.Content.ReadFromJsonAsync<OrderResponse>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(body);
        Assert.Equal(1, Assert.Single(body.Items).ProductId);
        Assert.Equal("user@example.com", body.Customer.Email);
        Assert.Equal("authorized", body.PaymentStatus);
        Assert.Equal("standard", body.ShippingInfo.Method);
    }

    [Fact]
    public async Task Unit_RejectedOrder_NeverCallsPaymentAuthorization()
    {
        var spy = new SpyPaymentAuthorization();
        var request = CreateRequest("past-date@example.com", 1);
        request.DeliveryDate = DateTime.UtcNow.AddDays(-3);

        var result = await CreateService(CreateRepository(stock: 2), spy)
            .CreateOrderAsync(request, CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.Equal(0, spy.Calls);
    }

    private sealed class SpyPaymentAuthorization : IPaymentAuthorizationStrategy
    {
        public int Calls { get; private set; }

        public PaymentAuthorizationResult Authorize(CreateOrderRequest request, Customer customer, string shippingMethod)
        {
            Calls++;
            return new(true, "authorized", "ref", null);
        }
    }

    private static OrderService CreateService(
        IOrderRepository repository, IPaymentAuthorizationStrategy? paymentAuthorization = null) =>
        new(repository, NullLogger<OrderService>.Instance, Options.Create(new OrderPricingOptions
        {
            UsTaxRate = 0.08m,
            StandardShipping = 8m,
            ExpressShipping = 20m,
            BulkSurcharge = 5m,
            BulkItemThreshold = 20,
            ManualApprovalLimit = 5000m
        }), paymentAuthorization ?? new DefaultPaymentAuthorizationStrategy());

    private static OrdersDbContext CreateSqliteContext(string dbName)
    {
        var options = new DbContextOptionsBuilder<OrdersDbContext>()
            .UseSqlite($"Data Source={dbName};Mode=Memory;Cache=Shared")
            .Options;
        var db = new OrdersDbContext(options);
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        return db;
    }

    private static FakeOrderRepository CreateRepository(int stock) =>
        new(new Product
        {
            Id = 1, Name = "Notebook", Sku = "NB-1", Price = 10m, Stock = stock, MaxPerOrder = 20, IsActive = true
        });

    private static CreateOrderRequest CreateRequest(string email, int quantity) => new()
    {
        Customer = new CustomerInput { Email = email, Name = "Ada" },
        Address = new AddressInput { Line1 = "1 Main", City = "Pune", PostalCode = "411045", Country = "IN" },
        PaymentToken = "tok_123",
        Lines = [new OrderLineInput { ProductId = 1, Quantity = quantity }]
    };

    private sealed class FakeOrderRepository(params Product[] products) : IOrderRepository
    {
        private readonly List<Customer> pendingCustomers = [];

        public List<Customer> Customers { get; } = [];
        public IReadOnlyDictionary<int, Product> Products { get; } = products.ToDictionary(product => product.Id);
        public List<OrderWriteSet> SavedWriteSets { get; } = [];

        public Task<Customer?> FindCustomerByEmailAsync(string email, CancellationToken ct) =>
            Task.FromResult(Customers.FirstOrDefault(customer => customer.Email == email));

        public Task<CustomerAddress?> FindAddressAsync(int customerId, string postalCode, CancellationToken ct) =>
            Task.FromResult<CustomerAddress?>(null);

        public Task<Coupon?> FindCouponAsync(string code, CancellationToken ct) =>
            Task.FromResult<Coupon?>(null);

        public Task<IReadOnlyDictionary<int, Product>> GetProductsByIdsAsync(
            IEnumerable<int> productIds, CancellationToken ct)
        {
            IReadOnlyDictionary<int, Product> selected = Products
                .Where(product => productIds.Contains(product.Key))
                .ToDictionary(product => product.Key, product => product.Value);
            return Task.FromResult(selected);
        }

        public Task<int> GetOrderCountForDateAsync(DateTime utcDate, CancellationToken ct) =>
            Task.FromResult(SavedWriteSets.Count);

        public void AddCustomer(Customer customer) => pendingCustomers.Add(customer);

        public Task SaveOrderAsync(OrderWriteSet writeSet, CancellationToken ct)
        {
            foreach (var customer in pendingCustomers)
            {
                customer.Id = Customers.Count + 1;
                Customers.Add(customer);
            }

            pendingCustomers.Clear();
            SavedWriteSets.Add(writeSet);
            return Task.CompletedTask;
        }
    }

    
}
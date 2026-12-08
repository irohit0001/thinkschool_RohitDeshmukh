using Microsoft.EntityFrameworkCore;
using RefactorGodMethodController;
using RefactorGodMethodController.Endpoints;
using RefactorGodMethodController.Repositories;
using RefactorGodMethodController.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddDbContext<OrdersDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")
        ?? "Data Source=orders.db"));
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IPaymentAuthorizationStrategy, DefaultPaymentAuthorizationStrategy>();
builder.Services.Configure<OrderPricingOptions>(builder.Configuration.GetSection("OrderPricing"));

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.UseExceptionHandler();
app.MapOrderEndpoints();
app.Run();

public partial class Program;
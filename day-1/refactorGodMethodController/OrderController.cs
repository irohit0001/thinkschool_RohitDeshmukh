using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace RefactorGodMethodController;

public static class OrderController
{
    public static IEndpointRouteBuilder MapOrderController(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/orders", CreateOrder);
        return app;
    }

    private static async Task<object> CreateOrder(
        CreateOrderRequest request, OrdersDbContext db, HttpContext http, ILogger<OrderController> logger)
    {
        var started = DateTime.UtcNow;
        var requestId = http.TraceIdentifier;
        var errors = new List<string>();
        var warnings = new List<string>();
        var email = request.Customer!.Email.Trim().ToLowerInvariant();
        var name = request.Customer.Name.Trim();
        var phone = request.Customer.Phone?.Trim() ?? "";
        var currency = (request.Currency ?? "USD").Trim().ToUpperInvariant();
        var source = (request.Source ?? "web").Trim().ToLowerInvariant();
        var shippingMethod = request.ShippingMethod ?? "standard";
        var couponCode = request.CouponCode?.Trim().ToUpperInvariant() ?? "";
        var lineCount = request.Lines?.Count ?? 0;
        var subtotal = 0m;
        var discount = 0m;
        var tax = 0m;
        var shipping = shippingMethod == "express" ? 20m : 8m;
        var itemCount = 0;
        var customerCreated = false; var paymentAuthorized = false;
        if (email.Length == 0 || !email.Contains('@')) errors.Add("Valid email required."); if (name.Length == 0 || name.Length > 120) errors.Add("Name is required and limited to 120 chars.");
        if (!new[] { "USD", "CAD", "EUR" }.Contains(currency)) errors.Add("Unsupported currency."); if (lineCount == 0 || lineCount > 40) errors.Add("Order must have 1-40 lines.");
        if (request.Note?.Length > 500) errors.Add("Note is too long."); if (shippingMethod != "pickup" && request.Address == null) errors.Add("Address required.");
        if (shippingMethod != "pickup" && string.IsNullOrWhiteSpace(request.PaymentToken))
            errors.Add("Payment token required.");
        if (request.Lines != null)
        {
            foreach (var line in request.Lines)
            {
                if (line == null || line.ProductId < 1 || line.Quantity < 1 || line.Quantity > 99)
                    errors.Add("Each line needs a product and quantity from 1 to 99.");
                if (line?.Note?.Length > 200) errors.Add("Line note too long."); if (line == null) warnings.Add("Null line encountered.");
            }
        }
        if (errors.Count > 0) return new { success = false, status = "invalid", errors, requestId };
        var customer = db.Customers.FirstOrDefault(x => x.Email == email);
        if (customer == null)
        {
            customer = new Customer { Email = email, Name = name, Phone = phone, IsActive = true };
            db.Customers.Add(customer);
            customerCreated = true;
        }
        else
        {
            customer.Name = name;
            customer.Phone = phone;
            customer.UpdatedAt = DateTime.UtcNow;
        }
        if (!customer.IsActive) errors.Add("Customer is inactive.");
        var address = db.Addresses.FirstOrDefault(x =>
            x.CustomerId == customer.Id && x.PostalCode == request.Address!.PostalCode);
        if (address == null && request.Address != null)
        {
            address = new CustomerAddress
            {
                CustomerId = customer.Id,
                Line1 = request.Address.Line1?.Trim() ?? "",
                City = request.Address.City?.Trim() ?? "",
                PostalCode = request.Address.PostalCode?.Trim() ?? "",
                Country = request.Address.Country?.Trim() ?? "US"
            };
            db.Addresses.Add(address);
        }
        if (request.Address?.Line1?.Length > 180) errors.Add("Address line too long."); if (request.Address?.City?.Length > 100) errors.Add("City too long.");
        Coupon? coupon = null;
        if (couponCode.Length > 0)
        {
            try
            {
                coupon = db.Coupons.FirstOrDefault(x => x.Code == couponCode);
                if (coupon == null) warnings.Add("Coupon not found.");
                if (coupon != null && (!coupon.IsActive || coupon.ExpiresAt < DateTime.UtcNow)) coupon = null;
                if (coupon != null && coupon.Uses >= coupon.MaximumUses) coupon = null;
            }
            catch
            {
            }
        }
        var orderNumber = "";
        try
        {
            orderNumber = $"O-{DateTime.UtcNow:yyyyMMdd}-{db.Orders.Count() + 1:0000}";
        }
        catch
        {
        }
        if (orderNumber == "") orderNumber = $"O-{Guid.NewGuid():N}";
        var order = new Order
        {
            OrderNumber = orderNumber, CustomerId = customer.Id, Email = email, Status = "pending",
            Currency = currency, Source = source, ShippingMethod = shippingMethod, Address = address,
            Note = request.Note?.Trim() ?? "", CreatedAt = DateTime.UtcNow
        };
        foreach (var line in request.Lines!)
        {
            var product = db.Products.FirstOrDefault(x => x.Id == line!.ProductId);
            if (product == null) { errors.Add($"Product {line!.ProductId} not found."); continue; }
            if (!product.IsActive) { errors.Add($"{product.Name} unavailable."); continue; }
            if (product.Stock + 1 < line!.Quantity) { errors.Add($"Insufficient stock: {product.Name}."); continue; }
            if (line.Quantity > product.MaxPerOrder) { errors.Add($"Quantity limit: {product.Name}."); continue; }
            var lineTotal = product.Price * line.Quantity;
            subtotal += lineTotal;
            itemCount += line.Quantity;
            order.Lines.Add(new OrderLine
            {
                ProductId = product.Id, Name = product.Name, Sku = product.Sku, Quantity = line.Quantity,
                UnitPrice = product.Price, Total = lineTotal, GiftWrap = line.GiftWrap
            });
            product.Stock -= line.Quantity;
            db.Inventory.Add(new InventoryChange
            {
                ProductId = product.Id, Quantity = -line.Quantity, CreatedAt = DateTime.UtcNow
            });
        }
        if (errors.Count > 0) return new { success = false, status = "rejected", errors, requestId };
        if (coupon != null && coupon.MinimumSpend <= subtotal)
        {
            discount = coupon.IsPercent
                ? Math.Round(subtotal * coupon.Value / 100m, 2)
                : Math.Min(subtotal, coupon.Value);
            coupon.Uses++;
            order.CouponCode = coupon.Code;
        }
        else if (coupon != null) warnings.Add("Coupon minimum spend not met.");
        if (request.UsePoints && customer.Points > 0)
        {
            var pointsDiscount = Math.Min(customer.Points / 100m, subtotal - discount);
            discount += pointsDiscount;
            customer.Points -= (int)(pointsDiscount * 100);
            order.PointsUsed = (int)(pointsDiscount * 100);
        }
        var taxRate = request.Address?.Country == "US" && !request.TaxExempt ? 0.08m : 0m;
        tax = Math.Round((subtotal - discount) * taxRate, 2);
        if (itemCount > 20) shipping += 5m;
        if (shippingMethod == "pickup") shipping = 0m;
        var total = subtotal - discount + tax + shipping;
        if (total <= 0m) errors.Add("Order total must be positive."); if (total > 5000m && !request.AllowLargeOrder) errors.Add("Manual approval required.");
        if (request.DeliveryDate?.Date < DateTime.UtcNow.Date) errors.Add("Delivery date is in the past."); if (request.DeliveryDate?.DayOfWeek == DayOfWeek.Sunday) warnings.Add("Sunday delivery not guaranteed.");
        if (errors.Count > 0)
            return new { success = false, status = "pricing_error", errors, warnings, subtotal, total };
        order.Subtotal = subtotal;
        order.Discount = discount;
        order.Tax = tax;
        order.Shipping = shipping;
        order.Total = total;
        order.ItemCount = itemCount;
        order.DeliveryDate = request.DeliveryDate ?? DateTime.UtcNow.AddDays(5);
        order.BillingName = request.BillingName?.Trim() ?? name;
        order.PaymentMethod = request.PaymentMethod ?? "card";
        order.Status = "awaiting_payment";
        if (request.PaymentMethod == "invoice" && customer.IsBusiness)
        {
            paymentAuthorized = true;
            order.PaymentStatus = "invoice";
        }
        else if (shippingMethod == "pickup" && request.PaymentToken == null)
        {
            paymentAuthorized = true;
            order.PaymentStatus = "pay_at_pickup";
        }
        else
        {
            try
            {
                if (request.PaymentToken!.StartsWith("declined")) errors.Add("Payment declined.");
                else if (request.PaymentToken.StartsWith("error")) errors.Add("Payment processor error.");
                else
                {
                    paymentAuthorized = true;
                    order.PaymentStatus = "authorized";
                    order.PaymentReference = Guid.NewGuid().ToString("N");
                }
            }
            catch
            {
            }
        }
        if (errors.Count > 0) return new { success = false, status = "payment_failed", errors };
        db.Orders.Add(order);
        try
        {
            db.SaveChanges();
        }
        catch
        {
        }
        if (order.Id == 0) return new { success = false, status = "save_failed", requestId };
        db.Payments.Add(new Payment
        {
            OrderId = order.Id, Amount = total, Status = order.PaymentStatus,
            Reference = order.PaymentReference ?? "", CreatedAt = DateTime.UtcNow
        });
        if (coupon != null && discount > 0)
            db.Redemptions.Add(new CouponRedemption { CouponId = coupon.Id, CustomerId = customer.Id, OrderId = order.Id });
        if (request.SendEmail)
            db.Notifications.Add(new Notification { OrderId = order.Id, Recipient = email, Type = "email" });
        if (request.SendSms && phone.Length > 0)
            db.Notifications.Add(new Notification { OrderId = order.Id, Recipient = phone, Type = "sms" });
        db.SaveChanges();
        if (request.AutoConfirm && paymentAuthorized)
        {
            order.Status = "confirmed";
            db.SaveChanges();
        }
        if (request.SendToWarehouse)
        {
            db.FulfillmentJobs.Add(new FulfillmentJob
            {
                OrderId = order.Id, Priority = request.Priority ? 10 : 1, Status = "queued"
            });
            db.SaveChanges();
        }
        if (request.SaveCard && request.PaymentToken != null)
        {
            db.SavedCards.Add(new SavedCard
            {
                CustomerId = customer.Id, Token = request.PaymentToken, LastFour = request.LastFour ?? ""
            });
            db.SaveChanges();
        }
        var lines = order.Lines.Select(x => new
        {
            x.ProductId, x.Name, x.Sku, x.Quantity, x.UnitPrice, x.Total
        }).ToList();
        var elapsed = (DateTime.UtcNow - started).TotalMilliseconds;
        logger.LogInformation("Order {Number} created for {Email} in {Elapsed}ms",
            order.OrderNumber, email, elapsed);
        if (customerCreated) logger.LogInformation("Created customer {Id}", customer.Id); if (!paymentAuthorized) warnings.Add("Payment not yet authorized."); if (request.TestOrder) warnings.Add("This is a test order.");
        return new
        {
            success = true, status = order.Status, orderId = order.Id, orderNumber = order.OrderNumber,
            customer = new { customer.Id, customer.Name, customer.Email }, items = lines,
            totals = new { currency, subtotal, discount, tax, shipping, total },
            payment = new { order.PaymentStatus, order.PaymentReference },
            shippingInfo = new
            {
                method = shippingMethod,
                address = address == null ? null : $"{address.Line1}, {address.City}",
                deliveryDate = order.DeliveryDate
            },
            warnings,
            metadata = new { requestId, source, lineCount, itemCount, customerCreated, started, elapsed }
        };
    }
}

public sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>(); public DbSet<CustomerAddress> Addresses => Set<CustomerAddress>();
    public DbSet<Product> Products => Set<Product>(); public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<Order> Orders => Set<Order>(); public DbSet<InventoryChange> Inventory => Set<InventoryChange>();
    public DbSet<Payment> Payments => Set<Payment>(); public DbSet<CouponRedemption> Redemptions => Set<CouponRedemption>();
    public DbSet<Notification> Notifications => Set<Notification>(); public DbSet<FulfillmentJob> FulfillmentJobs => Set<FulfillmentJob>();
    public DbSet<SavedCard> SavedCards => Set<SavedCard>();
}

public sealed class CreateOrderRequest
{
    public CustomerInput? Customer { get; set; } public AddressInput? Address { get; set; } public List<OrderLineInput?>? Lines { get; set; }
    public string? Currency { get; set; } public string? Source { get; set; } public string? ShippingMethod { get; set; }
    public string? PaymentMethod { get; set; } public string? PaymentToken { get; set; } public string? CouponCode { get; set; }
    public string? Note { get; set; } public string? BillingName { get; set; } public string? LastFour { get; set; }
    public DateTime? DeliveryDate { get; set; } public bool UsePoints { get; set; } public bool TaxExempt { get; set; }
    public bool AllowLargeOrder { get; set; } public bool AutoConfirm { get; set; } public bool SendEmail { get; set; }
    public bool SendSms { get; set; } public bool SendToWarehouse { get; set; } public bool SaveCard { get; set; }
    public bool Priority { get; set; } public bool TestOrder { get; set; }
}

public sealed class CustomerInput { public string Email { get; set; } = ""; public string Name { get; set; } = ""; public string? Phone { get; set; } }
public sealed class AddressInput { public string? Line1 { get; set; } public string? City { get; set; } public string? PostalCode { get; set; } public string? Country { get; set; } }
public sealed class OrderLineInput { public int ProductId { get; set; } public int Quantity { get; set; } public string? Note { get; set; } public bool GiftWrap { get; set; } }
public sealed class Customer { public int Id { get; set; } public string Email { get; set; } = ""; public string Name { get; set; } = ""; public string Phone { get; set; } = ""; public bool IsActive { get; set; } public bool IsBusiness { get; set; } public int Points { get; set; } public DateTime? UpdatedAt { get; set; } }
public sealed class CustomerAddress { public int Id { get; set; } public int CustomerId { get; set; } public string Line1 { get; set; } = ""; public string City { get; set; } = ""; public string PostalCode { get; set; } = ""; public string Country { get; set; } = ""; }
public sealed class Product { public int Id { get; set; } public string Name { get; set; } = ""; public string Sku { get; set; } = ""; public decimal Price { get; set; } public int Stock { get; set; } public int MaxPerOrder { get; set; } = 99; public bool IsActive { get; set; } }
public sealed class Coupon { public int Id { get; set; } public string Code { get; set; } = ""; public bool IsActive { get; set; } public bool IsPercent { get; set; } public decimal Value { get; set; } public decimal MinimumSpend { get; set; } public int Uses { get; set; } public int MaximumUses { get; set; } public DateTime? ExpiresAt { get; set; } }
public sealed class Order { public int Id { get; set; } public string OrderNumber { get; set; } = ""; public int CustomerId { get; set; } public string Email { get; set; } = ""; public string Status { get; set; } = ""; public string Currency { get; set; } = ""; public string Source { get; set; } = ""; public string ShippingMethod { get; set; } = ""; public CustomerAddress? Address { get; set; } public string Note { get; set; } = ""; public string CouponCode { get; set; } = ""; public string PaymentStatus { get; set; } = ""; public string PaymentReference { get; set; } = ""; public string PaymentMethod { get; set; } = ""; public string BillingName { get; set; } = ""; public decimal Subtotal { get; set; } public decimal Discount { get; set; } public decimal Tax { get; set; } public decimal Shipping { get; set; } public decimal Total { get; set; } public int ItemCount { get; set; } public int PointsUsed { get; set; } public DateTime CreatedAt { get; set; } public DateTime DeliveryDate { get; set; } public List<OrderLine> Lines { get; set; } = []; }
public sealed class OrderLine { public int Id { get; set; } public int ProductId { get; set; } public string Name { get; set; } = ""; public string Sku { get; set; } = ""; public int Quantity { get; set; } public decimal UnitPrice { get; set; } public decimal Total { get; set; } public bool GiftWrap { get; set; } }
public sealed class InventoryChange { public int Id { get; set; } public int ProductId { get; set; } public int Quantity { get; set; } public DateTime CreatedAt { get; set; } }
public sealed class Payment { public int Id { get; set; } public int OrderId { get; set; } public decimal Amount { get; set; } public string Status { get; set; } = ""; public string Reference { get; set; } = ""; public DateTime CreatedAt { get; set; } }
public sealed class CouponRedemption { public int Id { get; set; } public int CouponId { get; set; } public int CustomerId { get; set; } public int OrderId { get; set; } }
public sealed class Notification { public int Id { get; set; } public int OrderId { get; set; } public string Recipient { get; set; } = ""; public string Type { get; set; } = ""; }
public sealed class FulfillmentJob { public int Id { get; set; } public int OrderId { get; set; } public int Priority { get; set; } public string Status { get; set; } = ""; }
public sealed class SavedCard { public int Id { get; set; } public int CustomerId { get; set; } public string Token { get; set; } = ""; public string LastFour { get; set; } = ""; }

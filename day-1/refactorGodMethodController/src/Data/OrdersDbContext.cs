using Microsoft.EntityFrameworkCore;

namespace RefactorGodMethodController;

public sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>(); public DbSet<CustomerAddress> Addresses => Set<CustomerAddress>();
    public DbSet<Product> Products => Set<Product>(); public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<Order> Orders => Set<Order>(); public DbSet<InventoryChange> Inventory => Set<InventoryChange>();
    public DbSet<Payment> Payments => Set<Payment>(); public DbSet<CouponRedemption> Redemptions => Set<CouponRedemption>();
    public DbSet<Notification> Notifications => Set<Notification>(); public DbSet<FulfillmentJob> FulfillmentJobs => Set<FulfillmentJob>();
    public DbSet<SavedCard> SavedCards => Set<SavedCard>();
}
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace RefactorGodMethodController.Repositories;

public sealed class OrderRepository(
    OrdersDbContext db,
    ILogger<OrderRepository> logger) : IOrderRepository
{
    public Task<Customer?> FindCustomerByEmailAsync(string email, CancellationToken ct) =>
        db.Customers.FirstOrDefaultAsync(x => x.Email == email, ct);

    public Task<CustomerAddress?> FindAddressAsync(int customerId, string postalCode, CancellationToken ct) =>
        db.Addresses.FirstOrDefaultAsync(
            x => x.CustomerId == customerId && x.PostalCode == postalCode, ct);

    public Task<Coupon?> FindCouponAsync(string code, CancellationToken ct) =>
        db.Coupons.FirstOrDefaultAsync(x => x.Code == code, ct);

    public async Task<IReadOnlyDictionary<int, Product>> GetProductsByIdsAsync(
        IEnumerable<int> productIds, CancellationToken ct)
    {
        var ids = productIds.Distinct().ToList();
        return await db.Products
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);
    }

    public Task<int> GetOrderCountForDateAsync(DateTime utcDate, CancellationToken ct)
    {
        var start = utcDate.Date;
        var end = start.AddDays(1);
        return db.Orders.CountAsync(o => o.CreatedAt >= start && o.CreatedAt < end, ct);
    }

    public void AddCustomer(Customer customer) => db.Customers.Add(customer);

    public async Task SaveOrderAsync(OrderWriteSet writeSet, CancellationToken ct)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            db.Orders.Add(writeSet.Order);
            db.Inventory.AddRange(writeSet.InventoryChanges);
            db.Payments.AddRange(writeSet.Payments);
            db.Redemptions.AddRange(writeSet.Redemptions);
            db.Notifications.AddRange(writeSet.Notifications);
            db.FulfillmentJobs.AddRange(writeSet.FulfillmentJobs);
            db.SavedCards.AddRange(writeSet.SavedCards);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            logger.LogError(ex, "Database update failed while saving order {OrderNumber}", writeSet.Order.OrderNumber);
            throw;
        }
    }
}
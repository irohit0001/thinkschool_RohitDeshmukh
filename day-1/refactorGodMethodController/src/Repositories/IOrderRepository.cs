namespace RefactorGodMethodController.Repositories;

public sealed record OrderWriteSet(
    Order Order,
    IReadOnlyList<InventoryChange> InventoryChanges,
    IReadOnlyList<Payment> Payments,
    IReadOnlyList<CouponRedemption> Redemptions,
    IReadOnlyList<Notification> Notifications,
    IReadOnlyList<FulfillmentJob> FulfillmentJobs,
    IReadOnlyList<SavedCard> SavedCards);

public interface IOrderRepository
{
    Task<Customer?> FindCustomerByEmailAsync(string email, CancellationToken ct);
    Task<CustomerAddress?> FindAddressAsync(int customerId, string postalCode, CancellationToken ct);
    Task<Coupon?> FindCouponAsync(string code, CancellationToken ct);
    Task<IReadOnlyDictionary<int, Product>> GetProductsByIdsAsync(
        IEnumerable<int> productIds, CancellationToken ct);
    Task<int> GetOrderCountForDateAsync(DateTime utcDate, CancellationToken ct);
    void AddCustomer(Customer customer);
    Task SaveOrderAsync(OrderWriteSet writeSet, CancellationToken ct);
}
namespace RefactorGodMethodController.Services;

public interface IPaymentAuthorizationStrategy
{
    PaymentAuthorizationResult Authorize(
        CreateOrderRequest request,
        Customer customer,
        string shippingMethod);
}

public sealed record PaymentAuthorizationResult(
    bool IsAuthorized,
    string Status,
    string Reference,
    string? ErrorMessage);

public sealed class DefaultPaymentAuthorizationStrategy : IPaymentAuthorizationStrategy
{
    public PaymentAuthorizationResult Authorize(
        CreateOrderRequest request,
        Customer customer,
        string shippingMethod)
    {
        if (request.PaymentMethod == "invoice" && customer.IsBusiness)
            return new(true, "invoice", "", null);

        if (shippingMethod == "pickup" && request.PaymentToken is null)
            return new(true, "pay_at_pickup", "", null);

        if (request.PaymentToken!.StartsWith("declined", StringComparison.OrdinalIgnoreCase))
            return new(false, "pending", "", "Payment declined.");

        if (request.PaymentToken.StartsWith("error", StringComparison.OrdinalIgnoreCase))
            return new(false, "pending", "", "Payment processor error.");

        return new(true, "authorized", Guid.NewGuid().ToString("N"), null);
    }
}

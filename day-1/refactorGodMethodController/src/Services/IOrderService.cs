namespace RefactorGodMethodController.Services;

public sealed record OrderCreationOutcome(
    bool IsValid,
    IDictionary<string, string[]>? ValidationErrors,
    OrderResponse? Order);

/// <summary>Customer details returned with a created order.</summary>
public sealed record OrderCustomerResponse(int Id, string Name, string Email);

/// <summary>A purchased item returned with a created order.</summary>
public sealed record OrderLineResponse(
    int ProductId,
    string Name,
    string Sku,
    int Quantity,
    decimal UnitPrice,
    decimal Total);

/// <summary>Shipping details returned with a created order.</summary>
public sealed record OrderShippingInfoResponse(
    string Method,
    string? Address,
    DateTimeOffset DeliveryDate);

/// <summary>Represents a successfully created order.</summary>
public sealed record OrderResponse(
    int OrderId,
    string OrderNumber,
    string Status,
    OrderCustomerResponse Customer,
    IReadOnlyList<OrderLineResponse> Items,
    string Currency,
    decimal Subtotal,
    decimal Discount,
    decimal Tax,
    decimal Shipping,
    decimal Total,
    string PaymentStatus,
    string PaymentReference,
    string ShippingMethod,
    DateTimeOffset DeliveryDate,
    OrderShippingInfoResponse ShippingInfo,
    IReadOnlyList<string> Warnings);

public interface IOrderService
{
    Task<OrderCreationOutcome> CreateOrderAsync(CreateOrderRequest request, CancellationToken ct);
}
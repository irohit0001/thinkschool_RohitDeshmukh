namespace RefactorGodMethodController;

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

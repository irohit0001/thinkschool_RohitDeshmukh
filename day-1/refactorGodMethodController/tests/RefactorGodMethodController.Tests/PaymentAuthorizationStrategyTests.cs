using RefactorGodMethodController;
using RefactorGodMethodController.Services;

namespace RefactorGodMethodController.Tests;

public sealed class PaymentAuthorizationStrategyTests
{
    private static PaymentAuthorizationResult Authorize(
        string? method, string? token, bool isBusiness = false, string shipping = "standard") =>
        new DefaultPaymentAuthorizationStrategy().Authorize(
            new CreateOrderRequest { PaymentMethod = method, PaymentToken = token },
            new Customer { IsBusiness = isBusiness },
            shipping);

    [Fact]
    public void Business_customer_can_pay_by_invoice()
    {
        var result = Authorize("invoice", null, isBusiness: true);

        Assert.True(result.IsAuthorized);
        Assert.Equal("invoice", result.Status);
    }

    [Theory]
    [InlineData("invoice", false)] // not a business
    [InlineData("Invoice", true)]  // the match is case-sensitive
    public void Otherwise_invoice_falls_through_to_the_token(string method, bool isBusiness)
    {
        var result = Authorize(method, "tok_123", isBusiness);

        Assert.Equal("authorized", result.Status);
        Assert.NotEmpty(result.Reference);
    }

    [Fact]
    public void Pickup_without_a_token_is_paid_at_pickup()
    {
        Assert.Equal("pay_at_pickup", Authorize("card", null, shipping: "pickup").Status);
    }

    [Theory]
    [InlineData("declined_card", "Payment declined.")]
    [InlineData("DECLINED", "Payment declined.")]
    [InlineData("error_gateway", "Payment processor error.")]
    public void Failing_tokens_are_not_authorized(string token, string message)
    {
        var result = Authorize("card", token);

        Assert.False(result.IsAuthorized);
        Assert.Equal(message, result.ErrorMessage);
        Assert.Empty(result.Reference);
    }
}

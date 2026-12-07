namespace RefactorGodMethodController.Services;

public sealed class OrderPricingOptions
{
    public decimal UsTaxRate { get; set; }
    public decimal StandardShipping { get; set; }
    public decimal ExpressShipping { get; set; }
    public decimal BulkSurcharge { get; set; }
    public int BulkItemThreshold { get; set; }
    public decimal ManualApprovalLimit { get; set; }
}

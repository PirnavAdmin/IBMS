using System.ComponentModel.DataAnnotations;

namespace Billing.Contracts;

public class SendInvoiceRequest
{
    public bool? AllowPartialPayments { get; set; }
    public bool? IncludePayOnlineButton { get; set; }

    [Range(0, 999999999.99, ErrorMessage = "Minimum payment amount must be non-negative.")]
    public decimal? MinimumPaymentAmount { get; set; }

    [Range(0, 100, ErrorMessage = "Minimum payment percentage must be between 0 and 100.")]
    public decimal? MinimumPaymentPercentage { get; set; }
}

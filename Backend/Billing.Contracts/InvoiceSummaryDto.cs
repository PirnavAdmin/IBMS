namespace Billing.Contracts;

public class InvoiceSummaryDto
{
    public string Currency { get; set; } = "INR";
    public decimal TotalInvoiced { get; set; }
    public int IssuedInvoiceCount { get; set; }
    public decimal TotalPaid { get; set; }
    public int PaidInvoiceCount { get; set; }
    public decimal TotalOutstanding { get; set; }
    public int OutstandingInvoiceCount { get; set; }
    public int UnpaidInvoiceCount { get; set; }
    public int PartiallyPaidInvoiceCount { get; set; }
    public int DueDateInvoiceCount { get; set; }
    public int RecentlyIssuedInvoiceCount { get; set; }
    public decimal OverdueAmount { get; set; }
    public int OverdueCount { get; set; }
    public int DraftCount { get; set; }
    public decimal DraftAmount { get; set; }
}

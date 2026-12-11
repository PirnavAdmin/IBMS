namespace Billing.Contracts;

public class ProductQueryParameters
{
    private const int MaxPageSize = 100;
    private int _pageSize = 10;
    private int _pageNumber = 1;

    public string? Search { get; set; }

    public string? Category { get; set; }

    public int? CategoryId { get; set; }

    public string? Status { get; set; }

    public bool? IsActive { get; set; }

    public bool? IsVisibleToCustomers { get; set; }

    public string? Type { get; set; }

    public int PageNumber
    {
        get => _pageNumber;
        set => _pageNumber = value < 1 ? 1 : value;
    }

    public int PageSize
    {
        get => _pageSize;
        set => _pageSize = value < 1 ? 10 : (value > MaxPageSize ? MaxPageSize : value);
    }

    public string? SortBy { get; set; } = "createdAt";

    public string? SortOrder { get; set; } = "desc";
}

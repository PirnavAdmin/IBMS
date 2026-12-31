using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Billing.Contracts;

public class UpdateProductRequest
{
    [StringLength(64, ErrorMessage = "Product code cannot exceed 64 characters.")]
    public string? ProductCode { get; set; }

    [Required(ErrorMessage = "Product name is required.")]
    [StringLength(256, MinimumLength = 2, ErrorMessage = "Product name must be between 2 and 256 characters.")]
    [RegularExpression(@"^[a-zA-Z0-9\s.,\-_/()'+]+$", ErrorMessage = "Product name can only contain letters, numbers, spaces, and standard characters (- _ . / ( ) ' +).")]
    public string Name { get; set; } = string.Empty;

    [StringLength(1000, ErrorMessage = "Description cannot exceed 1000 characters.")]
    public string? Description { get; set; }

    [StringLength(32, ErrorMessage = "Type cannot exceed 32 characters.")]
    public string Type { get; set; } = "Product";

    [StringLength(128, ErrorMessage = "Category name cannot exceed 128 characters.")]
    public string? Category { get; set; }

    [StringLength(32, ErrorMessage = "Unit cannot exceed 32 characters.")]
    public string Unit { get; set; } = "Piece";

    [Required(ErrorMessage = "Price is required.")]
    [Range(0.00, 999999999.99, ErrorMessage = "Price must be a non-negative number.")]
    public decimal Price { get; set; }

    [StringLength(10, ErrorMessage = "Currency cannot exceed 10 characters.")]
    public string Currency { get; set; } = "INR";

    [StringLength(64, ErrorMessage = "Tax category cannot exceed 64 characters.")]
    public string? TaxCategory { get; set; }

    private string? _hsnSacCode;

    [StringLength(32, ErrorMessage = "HSN/SAC code cannot exceed 32 characters.")]
    public string? HsnSacCode
    {
        get => _hsnSacCode;
        set => _hsnSacCode = value;
    }

    /// <summary>
    /// Alias property for frontend compatibility where field name is sent as "hsnSac".
    /// </summary>
    [StringLength(32, ErrorMessage = "HSN/SAC code cannot exceed 32 characters.")]
    public string? HsnSac
    {
        get => _hsnSacCode;
        set => _hsnSacCode = value ?? _hsnSacCode;
    }

    [JsonConverter(typeof(BooleanOrYesNoJsonConverter))]
    public bool DiscountAllowed { get; set; } = true;

    private decimal? _discountPercent = 0.00m;

    [Range(0.00, 100.00, ErrorMessage = "Discount percent must be between 0 and 100.")]
    public decimal? DiscountPercent
    {
        get => _discountPercent;
        set => _discountPercent = value ?? _discountPercent;
    }

    public decimal? Discount
    {
        get => _discountPercent;
        set => _discountPercent = value ?? _discountPercent;
    }

    public decimal? DiscountPercentage
    {
        get => _discountPercent;
        set => _discountPercent = value ?? _discountPercent;
    }

    [StringLength(32, ErrorMessage = "Status cannot exceed 32 characters.")]
    public string Status { get; set; } = "Active";

    [StringLength(1000, ErrorMessage = "Image URL cannot exceed 1000 characters.")]
    public string? ImageUrl { get; set; }

    public bool IsVisibleToCustomers { get; set; } = true;

    public bool IsSubscriptionEnabled { get; set; } = false;

    public int? ExternalApplicationId { get; set; }

    public string? RowVersion { get; set; }

    public List<ServicePricingPlanRequest>? PricingPlans { get; set; }

    [Range(0.00, 999999999.99, ErrorMessage = "Weekly price must be a non-negative number.")]
    public decimal? WeeklyPrice { get; set; }

    [Range(0.00, 999999999.99, ErrorMessage = "Monthly price must be a non-negative number.")]
    public decimal? MonthlyPrice { get; set; }

    [Range(0.00, 999999999.99, ErrorMessage = "Quarterly price must be a non-negative number.")]
    public decimal? QuarterlyPrice { get; set; }

    [Range(0.00, 999999999.99, ErrorMessage = "Half-yearly price must be a non-negative number.")]
    public decimal? HalfYearlyPrice { get; set; }

    [Range(0.00, 999999999.99, ErrorMessage = "Yearly price must be a non-negative number.")]
    public decimal? YearlyPrice { get; set; }
}

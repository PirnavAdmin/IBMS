using System.Security.Claims;
using Billing.API.Common;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Billing.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/products")]
[Consumes("application/json")]
public class ProductsController : ControllerBase
{
    private readonly IProductService _productService;
    private readonly ILogger<ProductsController> _logger;

    public ProductsController(
        IProductService productService,
        ILogger<ProductsController> logger)
    {
        _productService = productService;
        _logger = logger;
    }

    /// <summary>
    /// Create a new product or service record scoped to current tenant. (IBMSBE-001)
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<ProductDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateProduct([FromBody] CreateProductRequest request)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue)
        {
            if (User.IsInRole("SuperAdmin"))
            {
                return BadRequest(new { success = false, message = "Target tenant ID must be specified via X-Tenant-Id header or query parameter for SuperAdmin." });
            }
            return Forbid();
        }

        var result = await _productService.CreateProductAsync(request, tenantId.Value);

        if (!result.Success)
        {
            return BadRequest(result);
        }

        return CreatedAtAction(
            nameof(GetProductById),
            new { id = result.Data!.Id },
            result);
    }

    /// <summary>
    /// Retrieve the next auto-increment product code for current tenant.
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,User")]
    [HttpGet("next-code")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNextProductCode()
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue)
        {
            if (User.IsInRole("SuperAdmin"))
            {
                return BadRequest(new { success = false, message = "Target tenant ID must be specified via X-Tenant-Id header for SuperAdmin." });
            }
            return Forbid();
        }

        var result = await _productService.GetNextProductCodeAsync(tenantId.Value);
        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Ok(result);
    }

    /// <summary>
    /// Retrieve a paginated list of products with search, filtering, and sorting. (IBMSBE-002)
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,User,Customer")]
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<ProductDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProducts(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? search = null,
        [FromQuery] string? category = null,
        [FromQuery] int? categoryId = null,
        [FromQuery] string? status = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] string? type = null,
        [FromQuery] string? sortBy = "createdAt",
        [FromQuery] string? sortOrder = "desc")
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin"))
        {
            return Forbid();
        }

        // Handle explicit query parameter overrides
        bool? resolvedIsActive = isActive;
        if (!resolvedIsActive.HasValue && Request.Query.TryGetValue("isActive", out var isActiveQueryVal) &&
            bool.TryParse(isActiveQueryVal, out var parsedActive))
        {
            resolvedIsActive = parsedActive;
        }

        var isCustomerUser = User.IsCustomerPortalUser();
        var query = new ProductQueryParameters
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            Search = string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
            Category = string.IsNullOrWhiteSpace(category) ? null : category.Trim(),
            CategoryId = categoryId,
            Status = isCustomerUser ? "Active" : (string.IsNullOrWhiteSpace(status) ? null : status.Trim()),
            IsActive = isCustomerUser ? true : resolvedIsActive,
            IsVisibleToCustomers = isCustomerUser ? true : null,
            Type = string.IsNullOrWhiteSpace(type) ? null : type.Trim(),
            SortBy = string.IsNullOrWhiteSpace(sortBy) ? "createdAt" : sortBy.Trim(),
            SortOrder = string.IsNullOrWhiteSpace(sortOrder) ? "desc" : sortOrder.Trim()
        };

        var result = await _productService.GetProductsAsync(query, tenantId);
        return Ok(result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]
    [HttpGet("customer-catalog")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<ProductDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCustomerCatalog(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 24,
        [FromQuery] string? search = null,
        [FromQuery] string? category = null,
        [FromQuery] int? categoryId = null,
        [FromQuery] string? type = null,
        [FromQuery] string? sortBy = "name",
        [FromQuery] string? sortOrder = "asc")
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue)
        {
            return Forbid();
        }

        var query = new ProductQueryParameters
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            Search = string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
            Category = string.IsNullOrWhiteSpace(category) ? null : category.Trim(),
            CategoryId = categoryId,
            Status = "Active",
            IsActive = true,
            IsVisibleToCustomers = true,
            Type = string.IsNullOrWhiteSpace(type) ? null : type.Trim(),
            SortBy = string.IsNullOrWhiteSpace(sortBy) ? "name" : sortBy.Trim(),
            SortOrder = string.IsNullOrWhiteSpace(sortOrder) ? "asc" : sortOrder.Trim()
        };

        var result = await _productService.GetProductsAsync(query, tenantId.Value);
        return Ok(result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,User")]
    [HttpPost("upload-image")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadProductImage(IFormFile? file)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue)
        {
            return Forbid();
        }

        if (file == null || file.Length == 0)
        {
            return BadRequest(ApiResponse<string>.Fail("No image file uploaded."));
        }

        if (file.Length > 2 * 1024 * 1024)
        {
            return BadRequest(ApiResponse<string>.Fail("Image size cannot exceed 2 MB."));
        }

        var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant();
        var allowed = new[] { ".png", ".jpg", ".jpeg", ".webp", ".gif" };
        if (string.IsNullOrWhiteSpace(ext) || !allowed.Contains(ext))
        {
            return BadRequest(ApiResponse<string>.Fail("Only PNG, JPG, JPEG, WEBP, or GIF images are allowed."));
        }

        var folder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads", "products", tenantId.Value.ToString());
        Directory.CreateDirectory(folder);
        var fileName = $"{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(folder, fileName);

        await using (var stream = new FileStream(fullPath, FileMode.Create))
        {
            await file.CopyToAsync(stream);
        }

        var relativeUrl = $"/api/v1/products/images/{tenantId.Value}/{fileName}";
        return Ok(ApiResponse<string>.Ok(relativeUrl, "Product image uploaded successfully."));
    }

    [AllowAnonymous]
    [HttpGet("images/{tenantId:int}/{fileName}")]
    public IActionResult GetProductImage(int tenantId, string fileName)
    {
        if (tenantId <= 0 || string.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName)
        {
            return NotFound();
        }

        var fullPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads", "products", tenantId.ToString(), fileName);
        if (!System.IO.File.Exists(fullPath))
        {
            return NotFound();
        }

        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var contentType = ext switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => "application/octet-stream"
        };

        return PhysicalFile(fullPath, contentType);
    }

    /// <summary>
    /// Retrieve product details and specifications by product ID. (IBMSBE-003)
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,User,Customer")]
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<ProductDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProductById([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin"))
        {
            return Forbid();
        }

        var result = await _productService.GetProductByIdAsync(id, tenantId);

        if (!result.Success)
        {
            return NotFound(result);
        }

        if (User.IsCustomerPortalUser() && (!result.Data!.IsActive || !result.Data.IsVisibleToCustomers))
        {
            return NotFound(ApiResponse<ProductDto>.Fail("Product not available in customer catalog."));
        }

        return Ok(result);
    }

    /// <summary>
    /// Update existing product information. (IBMSBE-004)
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<ProductDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateProduct([FromRoute] int id, [FromBody] UpdateProductRequest request)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin"))
        {
            return Forbid();
        }

        var result = await _productService.UpdateProductAsync(id, request, tenantId);

        if (!result.Success)
        {
            if (result.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return NotFound(result);
            }
            return BadRequest(result);
        }

        return Ok(result);
    }

    /// <summary>
    /// Deactivate product record safely without physical deletion to protect historical invoice integrity. (IBMSBE-012)
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]
    [HttpPatch("{id:int}/deactivate")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeactivateProduct([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin"))
        {
            return Forbid();
        }

        var result = await _productService.DeactivateProductAsync(id, tenantId);
        if (!result.Success)
        {
            return NotFound(result);
        }

        return Ok(result);
    }

    /// <summary>
    /// Deactivate product record to preserve financial and historical invoice records. (IBMSBE-012)
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteProduct([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin"))
        {
            return Forbid();
        }

        var result = await _productService.DeactivateProductAsync(id, tenantId);
        if (!result.Success)
        {
            return NotFound(result);
        }

        return Ok(result);
    }

    /// <summary>
    /// Validate that product is active and eligible for invoice line item selection. (IBMSBE-011)
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,User")]
    [HttpGet("{id:int}/validate-invoice")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ValidateProductForInvoice([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue)
        {
            if (User.IsInRole("SuperAdmin"))
            {
                return BadRequest(new { success = false, message = "Target tenant ID must be specified via X-Tenant-Id header for SuperAdmin." });
            }
            return Forbid();
        }

        var result = await _productService.ValidateProductForInvoicingAsync(id, tenantId.Value);
        if (!result.Success)
        {
            if (result.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return NotFound(result);
            }
            return BadRequest(result);
        }

        return Ok(result);
    }


    private int? GetTenantId()
    {
        var tenantClaim = User.FindFirst("TenantId")?.Value
                          ?? User.FindFirst("tenant_id")?.Value;

        if (int.TryParse(tenantClaim, out var tenantId) && tenantId > 0)
        {
            return tenantId;
        }

        if (User.IsInRole("SuperAdmin"))
        {
            if (Request.Headers.TryGetValue("X-Tenant-Id", out var headerVal) &&
                int.TryParse(headerVal, out var headerTenantId) && headerTenantId > 0)
            {
                return headerTenantId;
            }

            if (Request.Query.TryGetValue("tenantId", out var queryVal) &&
                int.TryParse(queryVal, out var queryTenantId) && queryTenantId > 0)
            {
                return queryTenantId;
            }

            return 1; // Default to tenant 1 (Default Organization) for SuperAdmin if not explicitly specified
        }

        return null;
    }
}

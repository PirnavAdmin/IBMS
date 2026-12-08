using System.Security.Claims;
using System.Text.Json;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Billing.API.Controllers;

[Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]
[ApiController]
[Route("api/v1/customers")]
[Consumes("application/json")]
public class CustomersController : ControllerBase
{
    private readonly ICustomerService _customerService;
    private readonly IAuditService _auditService;

    private readonly IDocumentStorageService? _documentStorage;
    private readonly ILogger<CustomersController> _logger;

    public CustomersController(
        ICustomerService customerService,
        IAuditService auditService,
        ILogger<CustomersController> logger,
        IDocumentStorageService? documentStorage = null)
    {
        _customerService = customerService;
        _auditService = auditService;

        _documentStorage = documentStorage;
        _logger = logger;
    }

    /// <summary>
    /// Create a new customer record scoped to current tenant.
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateCustomer([FromBody] CreateCustomerRequest request)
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

        var result = await _customerService.CreateCustomerAsync(request, tenantId.Value);

        if (!result.Success)
        {
            return BadRequest(result);
        }

        // Record CREATE audit event (IBMSBE-Audit-02)
        await _auditService.RecordCustomerCreatedAsync(
            tenantId.Value,
            result.Data!.Id,
            result.Data.Name,
            GetUserName(),
            request);

        return CreatedAtAction(
            nameof(GetCustomerById),
            new { id = result.Data!.Id },
            result);
    }

    [HttpPost("with-identity-document")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> CreateCustomerWithIdentityDocument([FromForm] CreateCustomerWithIdentityDocumentForm form, CancellationToken cancellationToken)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();
        if (_documentStorage == null) return StatusCode(StatusCodes.Status503ServiceUnavailable, ApiResponse<CustomerDto>.Fail("Identity document storage is not configured."));
        if (form?.Document == null || form.Document.Length == 0) return BadRequest(ApiResponse<CustomerDto>.Fail("Select an identity document to upload."));

        CreateCustomerRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<CreateCustomerRequest>(form.CustomerJson ?? "", new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException)
        {
            return BadRequest(ApiResponse<CustomerDto>.Fail("Customer details could not be read."));
        }
        if (request == null) return BadRequest(ApiResponse<CustomerDto>.Fail("Customer details are required."));
        if (string.IsNullOrWhiteSpace(request.Country) || string.Equals(request.Country.Trim(), "India", StringComparison.OrdinalIgnoreCase))
            return BadRequest(ApiResponse<CustomerDto>.Fail("Identity document upload is only used for customers outside India."));

        var file = form.Document;
        if (file.Length > 5 * 1024 * 1024) return BadRequest(ApiResponse<CustomerDto>.Fail("Identity document must be 5 MB or smaller."));
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var contentType = extension switch { ".pdf" => "application/pdf", ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", _ => null };
        if (contentType == null) return BadRequest(ApiResponse<CustomerDto>.Fail("Only PDF, PNG, or JPG identity documents are supported."));

        await using var stream = new MemoryStream();
        await file.CopyToAsync(stream, cancellationToken);
        var bytes = stream.ToArray();
        var isValidContent = extension switch
        {
            ".pdf" => bytes.Length >= 5 && bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8),
            ".png" => bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            ".jpg" or ".jpeg" => bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
            _ => false,
        };
        if (!isValidContent) return BadRequest(ApiResponse<CustomerDto>.Fail("The uploaded file does not match its PDF, PNG, or JPG format."));

        string? storagePath = null;
        try
        {
            var safeName = Path.GetFileName(file.FileName);
            storagePath = await _documentStorage.SaveDocumentAsync(bytes, $"customer_identity_{Guid.NewGuid():N}{extension}", contentType, tenantId.Value, cancellationToken);
            request.IdentityDocumentPath = storagePath;
            request.IdentityDocumentName = safeName;
            request.IdentityDocumentContentType = contentType;
            request.IdentityDocumentSizeBytes = file.Length;
            request.IdentityDocumentCountry = request.Country.Trim();

            var result = await _customerService.CreateCustomerAsync(request, tenantId.Value);
            if (!result.Success)
            {
                await _documentStorage.DeleteDocumentAsync(storagePath, tenantId.Value, cancellationToken);
                storagePath = null;
                return BadRequest(result);
            }
            // The customer now owns the stored document. Keep it if later audit/response work fails.
            storagePath = null;
            await _auditService.RecordCustomerCreatedAsync(tenantId.Value, result.Data!.Id, result.Data.Name, GetUserName(), request);
            return CreatedAtAction(nameof(GetCustomerById), new { id = result.Data.Id }, result);
        }
        catch (Exception ex)
        {
            if (storagePath != null)
            {
                try { await _documentStorage.DeleteDocumentAsync(storagePath, tenantId.Value, cancellationToken); }
                catch (Exception cleanupError) { _logger.LogWarning(cleanupError, "Could not remove staged identity document for tenant {TenantId}", tenantId.Value); }
            }
            _logger.LogError(ex, "Customer creation with identity document failed for tenant {TenantId}", tenantId.Value);
            return StatusCode(StatusCodes.Status500InternalServerError, ApiResponse<CustomerDto>.Fail("Customer could not be created with its identity document."));
        }
    }

    [HttpGet("{id:int}/identity-document")]
    public async Task<IActionResult> GetCustomerIdentityDocument([FromRoute] int id, CancellationToken cancellationToken)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin")) return Forbid();
        if (_documentStorage == null) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        var result = await _customerService.GetCustomerByIdAsync(id, tenantId);
        if (!result.Success || result.Data == null) return NotFound(result);
        if (User.IsInRole("Customer") && !IsAuthorizedCustomer(result.Data.Email)) return Forbid();
        if (string.IsNullOrWhiteSpace(result.Data.IdentityDocumentPath)) return NotFound(ApiResponse<string>.Fail("No identity document is stored for this customer."));
        try
        {
            var bytes = await _documentStorage.GetDocumentAsync(result.Data.IdentityDocumentPath, tenantId ?? result.Data.TenantId, cancellationToken);
            return File(bytes, result.Data.IdentityDocumentContentType ?? "application/octet-stream", result.Data.IdentityDocumentName ?? "identity-document");
        }
        catch (FileNotFoundException) { return NotFound(ApiResponse<string>.Fail("The stored identity document could not be found.")); }
    }

    /// <summary>
    /// Retrieve the next auto-increment customer code for the current tenant.
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,User,Customer")]
    [HttpGet("next-code")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNextCustomerCode()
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

        var result = await _customerService.GetNextCustomerCodeAsync(tenantId.Value);
        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Ok(result);
    }

    /// <summary>
    /// Retrieve a paginated list of customers with search, filtering, and sorting.
    /// </summary>
    /// <param name="pageNumber">Page number for pagination (Default: 1)</param>
    /// <param name="pageSize">Number of records per page (Default: 10, Max: 100)</param>
    /// <param name="status">Filter by status: Active, Inactive, or All</param>
    /// <param name="search">Search text across customer code, name, email, phone, company, or tax ID</param>
    /// <param name="customerType">Filter by customer type: Business, Individual, or Organization (or All)</param>
    /// <param name="taxId">Filter directly by Tax / GST / VAT ID</param>
    /// <param name="taxRegistration">Filter by tax registration status (Registered, Unregistered, All)</param>
    /// <param name="outstanding">Filter by outstanding balance status</param>
    /// <param name="sortBy">Sort field: createdAt, name, email, companyName, code, updatedAt</param>
    /// <param name="sortOrder">Sort direction: asc or desc (Default: desc)</param>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCustomers(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] CustomerStatus status = CustomerStatus.Active,
        [FromQuery] string? search = null,
        [FromQuery] string? customerType = null,
        [FromQuery] string? taxId = null,
        [FromQuery] string? taxRegistration = null,
        [FromQuery] string? outstanding = null,
        [FromQuery] string? sortBy = "createdAt",
        [FromQuery] string? sortOrder = "desc")
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin"))
        {
            return Forbid();
        }

        bool? resolvedIsActive = null;

        // 1. If frontend explicitly passed isActive query parameter (e.g. ?isActive=false or ?isActive=true)
        if (Request.Query.TryGetValue("isActive", out var isActiveVal) &&
            bool.TryParse(isActiveVal, out var parsedIsActive))
        {
            resolvedIsActive = parsedIsActive;
        }
        // 2. If status was explicitly passed in query string (from Frontend or Swagger)
        else if (Request.Query.TryGetValue("status", out var statusQueryVal))
        {
            var s = statusQueryVal.ToString().Trim();
            if (string.Equals(s, "inactive", StringComparison.OrdinalIgnoreCase))
                resolvedIsActive = false;
            else if (string.Equals(s, "active", StringComparison.OrdinalIgnoreCase))
                resolvedIsActive = true;
            else if (string.Equals(s, "all", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(s))
                resolvedIsActive = null;
            else
                resolvedIsActive = status switch
                {
                    CustomerStatus.Active => true,
                    CustomerStatus.Inactive => false,
                    _ => null
                };
        }
        // 3. Fallback to status parameter (e.g. Swagger default)
        else
        {
            // If neither 'status' nor 'isActive' was in query string (frontend default request on "All Statuses"), return all
            resolvedIsActive = null;
        }

        var effectiveSearch = !string.IsNullOrWhiteSpace(search)
            ? search.Trim()
            : (Request.Query.TryGetValue("search", out var searchVal) ? searchVal.ToString().Trim() : null);

        var effectiveCustomerType = !string.IsNullOrWhiteSpace(customerType)
            ? customerType.Trim()
            : (Request.Query.TryGetValue("customerType", out var cTypeVal) ? cTypeVal.ToString().Trim() : null);

        var effectiveTaxId = !string.IsNullOrWhiteSpace(taxId)
            ? taxId.Trim()
            : (Request.Query.TryGetValue("taxId", out var taxIdVal) ? taxIdVal.ToString().Trim() : null);

        var effectiveTaxRegistration = !string.IsNullOrWhiteSpace(taxRegistration)
            ? taxRegistration.Trim()
            : (Request.Query.TryGetValue("taxRegistration", out var taxRegVal) ? taxRegVal.ToString().Trim() : null);

        var effectiveOutstanding = !string.IsNullOrWhiteSpace(outstanding)
            ? outstanding.Trim()
            : (Request.Query.TryGetValue("outstanding", out var outstandingVal) ? outstandingVal.ToString().Trim() : null);

        var effectiveSortBy = !string.IsNullOrWhiteSpace(sortBy)
            ? sortBy.Trim()
            : (Request.Query.TryGetValue("sortBy", out var sortByVal) ? sortByVal.ToString().Trim() : "createdAt");

        var effectiveSortOrder = !string.IsNullOrWhiteSpace(sortOrder)
            ? sortOrder.Trim()
            : (Request.Query.TryGetValue("sortOrder", out var sortOrderVal) ? sortOrderVal.ToString().Trim() : "desc");

        var query = new CustomerQueryParameters
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            Search = string.IsNullOrWhiteSpace(effectiveSearch) ? null : effectiveSearch,
            CustomerType = string.IsNullOrWhiteSpace(effectiveCustomerType) ? null : effectiveCustomerType,
            TaxId = string.IsNullOrWhiteSpace(effectiveTaxId) ? null : effectiveTaxId,
            TaxRegistration = string.IsNullOrWhiteSpace(effectiveTaxRegistration) ? null : effectiveTaxRegistration,
            Outstanding = string.IsNullOrWhiteSpace(effectiveOutstanding) ? null : effectiveOutstanding,
            IsActive = resolvedIsActive,
            SortBy = effectiveSortBy,
            SortOrder = effectiveSortOrder
        };

        var result = await _customerService.GetCustomersAsync(query, tenantId);
        return Ok(result);
    }

    /// <summary>
    /// Retrieve customer directory KPI summary metrics (total, active, inactive, total outstanding).
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]
    [HttpGet("summary")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCustomerSummary()
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin"))
        {
            return Forbid();
        }

        var result = await _customerService.GetCustomerSummaryAsync(tenantId);
        return Ok(result);
    }

    /// <summary>
    /// Retrieve customer details and profile by customer ID.
    /// </summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCustomerById([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin"))
        {
            return Forbid();
        }

        var result = await _customerService.GetCustomerByIdAsync(id, tenantId);

        if (!result.Success)
        {
            return NotFound(result);
        }

        if (User.IsInRole("Customer") && !IsAuthorizedCustomer(result.Data?.Email))
        {
            return NotFound(ApiResponse<CustomerDto>.Fail("Customer not found", $"Customer with ID {id} was not found."));
        }

        return Ok(result);
    }

    /// <summary>
    /// Update existing customer profile information.
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]
    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateCustomer([FromRoute] int id, [FromBody] UpdateCustomerRequest request)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin"))
        {
            return Forbid();
        }

        var existingCustomer = await _customerService.GetCustomerByIdAsync(id, tenantId);
        var wasActive = existingCustomer.Success && (existingCustomer.Data?.IsActive ?? true);

        var result = await _customerService.UpdateCustomerAsync(id, request, tenantId);

        if (!result.Success)
        {
            if (string.Equals(result.Message, "Customer not found", StringComparison.OrdinalIgnoreCase))
            {
                return NotFound(result);
            }

            if (string.Equals(result.Message, "Concurrency conflict", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(StatusCodes.Status409Conflict, result);
            }

            return BadRequest(result);
        }

        // Record UPDATE or DEACTIVATE audit event (IBMSBE-Audit-02)
        var resolvedTenantId = tenantId ?? 1;
        var isNowInactive = request.IsActive == false || string.Equals(request.Status, "inactive", StringComparison.OrdinalIgnoreCase);
        if (wasActive && isNowInactive)
        {
            await _auditService.RecordCustomerDeactivatedAsync(
                resolvedTenantId,
                id,
                result.Data?.Name ?? "Customer",
                GetUserName(),
                "Customer deactivated via profile update");
        }
        else
        {
            var changesDescription = GetCustomerChangesDescription(existingCustomer.Data, request);
            await _auditService.RecordCustomerUpdatedAsync(
                resolvedTenantId,
                id,
                result.Data?.Name ?? "Customer",
                GetUserName(),
                changesDescription);
        }

        return Ok(result);
    }

    private static string GetCustomerChangesDescription(CustomerDto? existing, UpdateCustomerRequest req)
    {
        if (existing == null) return "Customer updated";

        var changed = new List<string>();

        if (req.Name != null && !string.Equals(existing.Name?.Trim(), req.Name.Trim(), StringComparison.Ordinal))
            changed.Add("Name");

        if (req.Email != null && !string.Equals(existing.Email?.Trim(), req.Email.Trim(), StringComparison.OrdinalIgnoreCase))
            changed.Add("Email");

        if (req.Phone != null && !string.Equals(existing.Phone?.Trim() ?? "", req.Phone.Trim() ?? "", StringComparison.Ordinal))
            changed.Add("Phone");

        if (req.CompanyName != null && !string.Equals(existing.CompanyName?.Trim() ?? "", req.CompanyName.Trim() ?? "", StringComparison.Ordinal))
            changed.Add("Company Name");

        if (req.CustomerType != null && !string.Equals(existing.CustomerType?.Trim() ?? "", req.CustomerType.Trim() ?? "", StringComparison.OrdinalIgnoreCase))
            changed.Add("Customer Type");

        if (req.TaxId != null && !string.Equals(existing.TaxId?.Trim() ?? "", req.TaxId.Trim() ?? "", StringComparison.Ordinal))
            changed.Add("Tax ID");

        if (req.Address != null && !string.Equals(existing.Address?.Trim() ?? "", req.Address.Trim() ?? "", StringComparison.Ordinal))
            changed.Add("Address");

        if (req.City != null && !string.Equals(existing.City?.Trim() ?? "", req.City.Trim() ?? "", StringComparison.Ordinal))
            changed.Add("City");

        if (req.State != null && !string.Equals(existing.State?.Trim() ?? "", req.State.Trim() ?? "", StringComparison.Ordinal))
            changed.Add("State");

        if (req.PostalCode != null && !string.Equals(existing.PostalCode?.Trim() ?? "", req.PostalCode.Trim() ?? "", StringComparison.Ordinal))
            changed.Add("Postal Code");

        if (req.Country != null && !string.Equals(existing.Country?.Trim() ?? "", req.Country.Trim() ?? "", StringComparison.Ordinal))
            changed.Add("Country");

        if (req.Website != null && !string.Equals(existing.Website?.Trim() ?? "", req.Website.Trim() ?? "", StringComparison.Ordinal))
            changed.Add("Website");

        if (req.Notes != null && !string.Equals(existing.Notes?.Trim() ?? "", req.Notes.Trim() ?? "", StringComparison.Ordinal))
            changed.Add("Notes");

        if (req.Currency != null && !string.Equals(existing.Currency?.Trim() ?? "", req.Currency.Trim() ?? "", StringComparison.OrdinalIgnoreCase))
            changed.Add("Currency");

        if (req.PaymentTerms != null && !string.Equals(existing.PaymentTerms?.Trim() ?? "", req.PaymentTerms.Trim() ?? "", StringComparison.Ordinal))
            changed.Add("Payment Terms");

        if (req.Status != null && !string.Equals(existing.Status?.Trim() ?? "", req.Status.Trim() ?? "", StringComparison.OrdinalIgnoreCase))
            changed.Add("Status");

        if (!changed.Any())
            return "Customer updated";

        return $"{string.Join(", ", changed)} updated";
    }

    /// <summary>
    /// Deactivate customer record without physical deletion.
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]
    [HttpPatch("{id:int}/deactivate")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeactivateCustomer([FromRoute] int id, [FromQuery, System.ComponentModel.DataAnnotations.StringLength(500)] string? reason = null)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin"))
        {
            return Forbid();
        }

        if (!string.IsNullOrWhiteSpace(reason))
        {
            var (isValid, errorMessage) = ValidateDeactivationReason(reason);
            if (!isValid)
            {
                return BadRequest(ApiResponse<CustomerDto>.Fail(
                    errorMessage,
                    errorCode: "INVALID_DEACTIVATION_REASON"));
            }
        }

        var result = await _customerService.DeactivateCustomerAsync(id, tenantId);

        if (!result.Success)
        {
            return NotFound(result);
        }

        // Record DEACTIVATE audit event (IBMSBE-Audit-02)
        await _auditService.RecordCustomerDeactivatedAsync(
            tenantId ?? 1,
            id,
            result.Data?.Name ?? "Customer",
            GetUserName(),
            string.IsNullOrWhiteSpace(reason) ? "Deactivated via customer management" : reason.Trim());

        return Ok(result);
    }

    /// <summary>
    /// Deactivate customer record to preserve business and transaction history.
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteCustomer([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin"))
        {
            return Forbid();
        }

        var result = await _customerService.DeactivateCustomerAsync(id, tenantId);

        if (!result.Success)
        {
            return NotFound(result);
        }

        // Record DEACTIVATE audit event (IBMSBE-Audit-02)
        await _auditService.RecordCustomerDeactivatedAsync(
            tenantId ?? 1,
            id,
            result.Data?.Name ?? "Customer",
            GetUserName(),
            "Deactivated via physical deletion prevention");

        result.Message = "Customer deactivated successfully. Historical records have been preserved.";
        return Ok(result);
    }

    /// <summary>
    /// Retrieve customer audit trail history displaying user, action, timestamp, and changes.
    /// </summary>
    [HttpGet("{id:int}/audit")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCustomerAuditHistory([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin"))
        {
            return Forbid();
        }

        var resolvedTenantId = tenantId ?? 1;
        var auditLogs = await _auditService.GetCustomerAuditHistoryAsync(resolvedTenantId, id);
        return Ok(ApiResponse<List<AuditLog>>.Ok(auditLogs, "Customer audit history retrieved successfully."));
    }

    /// <summary>
    /// Retrieve customer details with supporting information (profile, billing/shipping addresses, financial summary).
    /// </summary>
    [HttpGet("{id:int}/details")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCustomerDetails([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue && !User.IsInRole("SuperAdmin"))
        {
            return Forbid();
        }

        var result = await _customerService.GetCustomerDetailsAsync(id, tenantId);

        if (!result.Success)
        {
            return NotFound(result);
        }

        if (User.IsInRole("Customer") && !IsAuthorizedCustomer(result.Data?.Customer?.Email))
        {
            return NotFound(ApiResponse<CustomerDetailsDto>.Fail("Customer not found", $"Customer with ID {id} was not found."));
        }

        return Ok(result);
    }

    private int? GetTenantId()
    {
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
        }

        var tenantClaim = User.FindFirst("TenantId")?.Value
                          ?? User.FindFirst("tenant_id")?.Value;

        if (int.TryParse(tenantClaim, out var tenantId) && tenantId > 0)
        {
            return tenantId;
        }

        if (User.IsInRole("SuperAdmin"))
        {
            return null; // Cross-tenant access for SuperAdmin
        }

        return null;
    }

    private bool IsAuthorizedCustomer(string? customerEmail)
    {
        if (string.IsNullOrWhiteSpace(customerEmail)) return false;

        var userEmail = User.FindFirst(ClaimTypes.Email)?.Value
                        ?? User.FindFirst("email")?.Value;

        return string.Equals(customerEmail.Trim(), userEmail?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static (bool IsValid, string ErrorMessage) ValidateDeactivationReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return (true, string.Empty);
        }

        var trimmed = reason.Trim();
        if (trimmed.Length < 3)
        {
            return (false, "Deactivation reason must be at least 3 characters.");
        }

        if (trimmed.Length > 500)
        {
            return (false, "Deactivation reason cannot exceed 500 characters.");
        }

        return (true, string.Empty);
    }

    private string GetUserName() => User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst("name")?.Value ?? "Authorized User";
}

public sealed class CreateCustomerWithIdentityDocumentForm
{
    public string? CustomerJson { get; set; }
    public IFormFile? Document { get; set; }
}


using System.Security.Claims;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Currency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Billing.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1")]
[Consumes("application/json")]
public class CurrenciesController : ControllerBase
{
    private readonly ICurrencyService _currencyService;

    public CurrenciesController(ICurrencyService currencyService)
    {
        _currencyService = currencyService;
    }

    [HttpGet("currencies")]
    [ProducesResponseType(typeof(ApiResponse<List<CurrencyInfoDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSupportedCurrencies()
    {
        var tenantId = GetTenantId() ?? 1;
        var result = await _currencyService.GetSupportedCurrenciesAsync(tenantId);
        return Ok(result);
    }

    [HttpGet("currencies/rates")]
    [ProducesResponseType(typeof(ApiResponse<List<ExchangeRateDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetExchangeRates([FromQuery] string? baseCurrency = null)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _currencyService.GetExchangeRatesAsync(tenantId.Value, baseCurrency);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpGet("currencies/rate")]
    [ProducesResponseType(typeof(ApiResponse<ExchangeRateDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetExchangeRate(
        [FromQuery] string? fromCurrency,
        [FromQuery] string toCurrency,
        [FromQuery] bool forceRefresh = false)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var baseCode = string.IsNullOrWhiteSpace(fromCurrency)
            ? await _currencyService.ResolveBaseCurrencyAsync(tenantId.Value)
            : fromCurrency;

        var result = await _currencyService.GetExchangeRateAsync(tenantId.Value, baseCode, toCurrency, forceRefresh);
        if (!result.Success)
        {
            if (string.Equals(result.ErrorCode, "EXCHANGE_RATE_UNAVAILABLE", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, result);
            }
            return BadRequest(result);
        }

        return Ok(result);
    }

    [HttpPost("currencies/rates/refresh")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant")]
    [ProducesResponseType(typeof(ApiResponse<List<ExchangeRateDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> RefreshExchangeRates([FromBody] RefreshExchangeRatesRequest? request = null)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _currencyService.RefreshExchangeRatesAsync(tenantId.Value, request, GetUserName());
        if (!result.Success)
        {
            if (string.Equals(result.ErrorCode, "EXCHANGE_RATE_UNAVAILABLE", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, result);
            }
            return BadRequest(result);
        }

        return Ok(result);
    }

    [HttpPost("currencies/convert")]
    [ProducesResponseType(typeof(ApiResponse<ConvertCurrencyResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ConvertCurrency([FromBody] ConvertCurrencyRequest request)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _currencyService.ConvertAmountAsync(tenantId.Value, request);
        if (!result.Success)
        {
            if (string.Equals(result.ErrorCode, "EXCHANGE_RATE_UNAVAILABLE", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, result);
            }
            return BadRequest(result);
        }

        return Ok(result);
    }

    [HttpGet("settings/currency")]
    [ProducesResponseType(typeof(ApiResponse<CompanyCurrencySettingsDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCompanyCurrencySettings()
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _currencyService.GetCompanyCurrencySettingsAsync(tenantId.Value);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPut("settings/currency")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    [ProducesResponseType(typeof(ApiResponse<CompanyCurrencySettingsDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateCompanyCurrencySettings([FromBody] UpdateCompanyCurrencySettingsRequest request)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _currencyService.UpdateCompanyBaseCurrencyAsync(tenantId.Value, request, GetUserName());
        return result.Success ? Ok(result) : BadRequest(result);
    }

    private int? GetTenantId()
    {
        if (User.IsInRole("SuperAdmin"))
        {
            if (Request?.Headers != null && Request.Headers.TryGetValue("X-Tenant-Id", out var h) && int.TryParse(h, out var hId) && hId > 0)
                return hId;
            return 1;
        }

        var claim = User.FindFirst("TenantId")?.Value ?? User.FindFirst("tenant_id")?.Value;
        return int.TryParse(claim, out var tid) && tid > 0 ? tid : null;
    }

    private string GetUserName()
    {
        return User.FindFirst(ClaimTypes.Email)?.Value
            ?? User.FindFirst("name")?.Value
            ?? User.Identity?.Name
            ?? "System";
    }
}

using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

namespace Billing.API.Common;

public static class ControllerTenantExtensions
{
    /// <summary>
    /// Resolves the effective TenantId following platform security policy:
    /// 1. SuperAdmin users can explicitly select target tenants via X-Tenant-Id header or ?tenantId query param.
    /// 2. If no header/query is provided, SuperAdmin defaults to their assigned tenant claim (dual-role support), or fallback 1.
    /// 3. Non-SuperAdmin users (TenantAdmin, BillingManager, Accountant, Customer) are strictly bound to their token's tenant claim.
    ///    Any client-supplied X-Tenant-Id header is completely ignored to prevent privilege escalation.
    /// </summary>
    public static int? ResolveTenantId(this ControllerBase controller)
        => ResolveTenantId(controller.User, controller.Request);

    public static int? ResolveTenantId(ClaimsPrincipal? user, HttpRequest? request)
    {
        if (user == null) return null;

        var isSuperAdmin = user.IsInRole("SuperAdmin");

        if (isSuperAdmin)
        {
            var headers = request?.Headers;
            if (headers != null && headers.TryGetValue("X-Tenant-Id", out var h) && int.TryParse(h, out var hId) && hId > 0)
            {
                return hId;
            }

            var query = request?.Query;
            if (query != null && query.TryGetValue("tenantId", out var q) && int.TryParse(q, out var qId) && qId > 0)
            {
                return qId;
            }
        }

        var tenantClaim = user.FindFirst("TenantId")?.Value
                          ?? user.FindFirst("tenant_id")?.Value
                          ?? user.FindFirst("tenantId")?.Value;

        if (int.TryParse(tenantClaim, out var tid) && tid > 0)
        {
            return tid;
        }

        if (isSuperAdmin)
        {
            return 1;
        }

        return null;
    }

    public static bool IsCustomerPortalUser(this ClaimsPrincipal? user)
    {
        if (user == null) return false;
        var roles = user.FindAll(ClaimTypes.Role).Concat(user.FindAll("role")).Concat(user.FindAll("roles"))
            .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return roles.Count > 0 && roles.All(r => string.Equals(r, "Customer", StringComparison.OrdinalIgnoreCase));
    }

    public static int? ResolveUserId(this ClaimsPrincipal? user)
    {
        if (user == null) return null;
        var raw = user.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? user.FindFirst("UserId")?.Value
            ?? user.FindFirst("sub")?.Value;
        return int.TryParse(raw, out var id) && id > 0 ? id : null;
    }

    public static async Task<int?> ResolveRestrictedCustomerIdAsync(
        this ControllerBase controller,
        Billing.Application.Interfaces.ICustomerRepository? customerRepository = null,
        int? tenantId = null)
    {
        var user = controller.User;
        if (!user.IsCustomerPortalUser())
        {
            return null;
        }

        var claimVal = user.FindFirst("customer_id")?.Value ?? user.FindFirst("CustomerId")?.Value;
        if (int.TryParse(claimVal, out var cid) && cid > 0)
        {
            return cid;
        }

        var effectiveTenant = tenantId ?? controller.ResolveTenantId();
        var email = user.FindFirst(ClaimTypes.Email)?.Value ?? user.FindFirst("email")?.Value;
        if (customerRepository != null && effectiveTenant.HasValue && !string.IsNullOrWhiteSpace(email))
        {
            var customer = await customerRepository.GetByEmailAsync(email.Trim().ToLowerInvariant(), effectiveTenant.Value);
            if (customer != null)
            {
                return customer.Id;
            }
        }

        return -1;
    }
}

using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Billing.Application.Common;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Customer;
using Billing.Contracts.Platform;
using Billing.Domain.Entities;
using Billing.Domain.Enums;

namespace Billing.Application.Services;

public class CustomerInvitationService : ICustomerInvitationService
{
    public const string InvitationUsedMessage =
        "Invitation Already Used. This invitation link cannot be used again. Please contact your business administrator.";

    public const string InvitationEmailSubject = "You are invited to join IBMS Customer Portal";

    private static readonly TimeSpan InvitationLifetime = TimeSpan.FromHours(48);

    private static readonly string[] DefaultCustomerPermissions =
    {
        "billing.view",
        "products.view",
        "purchaserequests.view",
        "purchaserequests.create",
        "quotations.view",
        "invoices.view",
        "payments.view",
        "creditnotes.view"
    };

    private readonly ICustomerInvitationRepository _invitationRepository;
    private readonly ICustomerRepository _customerRepository;
    private readonly IUserRepository _userRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly IEmailService _emailService;
    private readonly IPlatformAdministrationService? _platformService;

    public CustomerInvitationService(
        ICustomerInvitationRepository invitationRepository,
        ICustomerRepository customerRepository,
        IUserRepository userRepository,
        ITenantRepository tenantRepository,
        IEmailService emailService,
        IPlatformAdministrationService? platformService = null)
    {
        _invitationRepository = invitationRepository;
        _customerRepository = customerRepository;
        _userRepository = userRepository;
        _tenantRepository = tenantRepository;
        _emailService = emailService;
        _platformService = platformService;
    }

    public async Task<ApiResponse<CustomerInvitationDto>> CreateInvitationAsync(
        CreateCustomerInvitationRequest request,
        int tenantId,
        int? createdByUserId)
    {
        if (tenantId <= 0)
        {
            return ApiResponse<CustomerInvitationDto>.Fail("Invalid tenant context.");
        }

        var customerName = (request.CustomerName ?? string.Empty).Trim();
        var rawEmail = (request.Email ?? string.Empty).Trim();
        var phoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();

        if (customerName.Length < 2)
        {
            return ApiResponse<CustomerInvitationDto>.Fail("Customer name must be at least 2 characters.");
        }

        if (!IsValidEmailFormat(rawEmail))
        {
            return ApiResponse<CustomerInvitationDto>.Fail("Please enter a valid customer email address.");
        }

        var normalizedEmail = rawEmail.ToLowerInvariant();
        var existingCustomer = await _customerRepository.GetByEmailAsync(normalizedEmail, tenantId);
        if (existingCustomer != null)
        {
            return ApiResponse<CustomerInvitationDto>.Fail(
                "This email is already associated with an existing customer in your workspace.");
        }

        var existingUser = await _userRepository.GetByEmailAsync(normalizedEmail);
        if (existingUser != null)
        {
            if (existingUser.TenantId != tenantId ||
                existingUser.Roles == null ||
                !existingUser.Roles.Any(r => string.Equals(r, "Customer", StringComparison.OrdinalIgnoreCase)))
            {
                return ApiResponse<CustomerInvitationDto>.Fail(
                    "An account with this email already exists in another workspace or role. Multi-tenant customer linking across tenants is not supported.");
            }

            return ApiResponse<CustomerInvitationDto>.Fail(
                "A customer portal login for this email already exists in your workspace.");
        }

        var existingPending = await _invitationRepository.GetPendingByEmailAsync(tenantId, normalizedEmail);
        var nowUtc = DateTime.UtcNow;
        if (existingPending != null)
        {
            if (existingPending.ExpiresAtUtc > nowUtc)
            {
                return ApiResponse<CustomerInvitationDto>.Fail(
                    "A pending invitation already exists for this email. You can resend or revoke it instead.");
            }

            existingPending.Status = CustomerInvitationStatus.Expired;
            existingPending.UpdatedAtUtc = nowUtc;
            await _invitationRepository.UpdateAsync(existingPending);
        }

        var tenant = await _tenantRepository.GetByIdAsync(tenantId);
        var tenantName = !string.IsNullOrWhiteSpace(tenant?.Name) ? tenant.Name.Trim() : $"Workspace #{tenantId}";

        var rawToken = GenerateSecureToken();
        var tokenHash = ComputeTokenHash(rawToken);

        var invitation = new CustomerInvitation
        {
            TenantId = tenantId,
            Tenant = tenant,
            CustomerName = customerName,
            Email = normalizedEmail,
            PhoneNumber = phoneNumber,
            TokenHash = tokenHash,
            Status = CustomerInvitationStatus.Pending,
            ExpiresAtUtc = nowUtc.Add(InvitationLifetime),
            CreatedAtUtc = nowUtc,
            CreatedByUserId = createdByUserId,
            RowVersion = nowUtc
        };

        await _invitationRepository.AddAsync(invitation);

        try
        {
            var body = BuildInvitationEmailHtml(tenantName, customerName, rawToken, invitation.ExpiresAtUtc);
            await _emailService.SendEmailForTenantAsync(
                tenantId,
                normalizedEmail,
                InvitationEmailSubject,
                body);
        }
        catch (Exception ex)
        {
            // Do not leave a pending invitation behind when the initial email could not be sent.
            try { await _invitationRepository.DeleteAsync(invitation); } catch { }
            return ApiResponse<CustomerInvitationDto>.Fail($"Failed to send invitation email: {ex.Message}");
        }

        return ApiResponse<CustomerInvitationDto>.Ok(
            MapToDto(invitation, tenantName, nowUtc),
            $"Invitation sent to {normalizedEmail}.");
    }

    public async Task<ApiResponse<PagedResult<CustomerInvitationDto>>> GetInvitationsAsync(
        int tenantId,
        CustomerInvitationQueryParameters query)
    {
        if (tenantId <= 0)
        {
            return ApiResponse<PagedResult<CustomerInvitationDto>>.Fail("Invalid tenant context.");
        }

        var (items, totalCount) = await _invitationRepository.GetPagedByTenantAsync(tenantId, query);
        var nowUtc = DateTime.UtcNow;
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var result = new PagedResult<CustomerInvitationDto>
        {
            Items = items.Select(i => MapToDto(i, i.Tenant?.Name, nowUtc)).ToList(),
            TotalCount = totalCount,
            PageNumber = page,
            PageSize = pageSize
        };

        return ApiResponse<PagedResult<CustomerInvitationDto>>.Ok(result);
    }

    public async Task<ApiResponse<CustomerInvitationDto>> ResendInvitationAsync(int invitationId, int tenantId)
    {
        if (tenantId <= 0)
        {
            return ApiResponse<CustomerInvitationDto>.Fail("Invalid tenant context.");
        }

        var invitation = await _invitationRepository.GetByIdAsync(invitationId, tenantId);
        if (invitation == null)
        {
            return ApiResponse<CustomerInvitationDto>.Fail("Invitation not found.");
        }

        if (invitation.Status == CustomerInvitationStatus.Accepted)
        {
            return ApiResponse<CustomerInvitationDto>.Fail("Accepted invitations cannot be resent.");
        }

        if (invitation.Status == CustomerInvitationStatus.Revoked)
        {
            return ApiResponse<CustomerInvitationDto>.Fail("Revoked invitations cannot be resent. Please create a new invitation.");
        }

        var previousHash = invitation.TokenHash;
        var previousExpires = invitation.ExpiresAtUtc;
        var previousStatus = invitation.Status;
        var previousUpdated = invitation.UpdatedAtUtc;

        var nowUtc = DateTime.UtcNow;
        var newRawToken = GenerateSecureToken();
        invitation.TokenHash = ComputeTokenHash(newRawToken);
        invitation.Status = CustomerInvitationStatus.Pending;
        invitation.ExpiresAtUtc = nowUtc.Add(InvitationLifetime);
        invitation.UpdatedAtUtc = nowUtc;

        await _invitationRepository.UpdateAsync(invitation);

        var tenantName = !string.IsNullOrWhiteSpace(invitation.Tenant?.Name)
            ? invitation.Tenant.Name.Trim()
            : (await _tenantRepository.GetByIdAsync(tenantId))?.Name ?? $"Workspace #{tenantId}";

        try
        {
            var body = BuildInvitationEmailHtml(tenantName, invitation.CustomerName, newRawToken, invitation.ExpiresAtUtc);
            await _emailService.SendEmailForTenantAsync(
                tenantId,
                invitation.Email,
                InvitationEmailSubject,
                body);
        }
        catch (Exception ex)
        {
            invitation.TokenHash = previousHash;
            invitation.ExpiresAtUtc = previousExpires;
            invitation.Status = previousStatus;
            invitation.UpdatedAtUtc = previousUpdated;
            try { await _invitationRepository.UpdateAsync(invitation); } catch { }
            return ApiResponse<CustomerInvitationDto>.Fail($"Failed to resend invitation email: {ex.Message}");
        }

        return ApiResponse<CustomerInvitationDto>.Ok(
            MapToDto(invitation, tenantName, nowUtc),
            $"Invitation resent to {invitation.Email}.");
    }

    public async Task<ApiResponse<CustomerInvitationDto>> RevokeInvitationAsync(int invitationId, int tenantId)
    {
        if (tenantId <= 0)
        {
            return ApiResponse<CustomerInvitationDto>.Fail("Invalid tenant context.");
        }

        var invitation = await _invitationRepository.GetByIdAsync(invitationId, tenantId);
        if (invitation == null)
        {
            return ApiResponse<CustomerInvitationDto>.Fail("Invitation not found.");
        }

        if (invitation.Status == CustomerInvitationStatus.Accepted)
        {
            return ApiResponse<CustomerInvitationDto>.Fail("Accepted invitations cannot be revoked.");
        }

        if (invitation.Status == CustomerInvitationStatus.Revoked)
        {
            return ApiResponse<CustomerInvitationDto>.Fail("Invitation is already revoked.");
        }

        var nowUtc = DateTime.UtcNow;
        invitation.Status = CustomerInvitationStatus.Revoked;
        invitation.RevokedAtUtc = nowUtc;
        invitation.UpdatedAtUtc = nowUtc;
        await _invitationRepository.UpdateAsync(invitation);

        return ApiResponse<CustomerInvitationDto>.Ok(
            MapToDto(invitation, invitation.Tenant?.Name, nowUtc),
            "Invitation revoked.");
    }

    public async Task<ApiResponse<CustomerInvitationValidationDto>> ValidateInvitationAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return ApiResponse<CustomerInvitationValidationDto>.Fail("Invalid invitation link.");
        }

        var tokenHash = ComputeTokenHash(token.Trim());
        var invitation = await _invitationRepository.GetByTokenHashAsync(tokenHash);
        if (invitation == null)
        {
            return ApiResponse<CustomerInvitationValidationDto>.Ok(new CustomerInvitationValidationDto
            {
                Valid = false,
                Code = "INVALID",
                Message = "This invitation link is invalid or has been replaced.",
                Status = "Invalid"
            });
        }

        var nowUtc = DateTime.UtcNow;
        var invalidCheck = ValidateInvitationState(invitation, nowUtc);
        if (invalidCheck != null)
        {
            return ApiResponse<CustomerInvitationValidationDto>.Ok(invalidCheck);
        }

        var tenantName = !string.IsNullOrWhiteSpace(invitation.Tenant?.Name)
            ? invitation.Tenant.Name.Trim()
            : $"Workspace #{invitation.TenantId}";

        return ApiResponse<CustomerInvitationValidationDto>.Ok(new CustomerInvitationValidationDto
        {
            Valid = true,
            Code = "VALID",
            Message = "Invitation is valid.",
            TenantName = tenantName,
            CustomerName = invitation.CustomerName,
            Email = invitation.Email,
            PhoneNumber = invitation.PhoneNumber,
            ExpiresAtUtc = invitation.ExpiresAtUtc,
            Status = "Pending"
        });
    }

    public async Task<ApiResponse<AcceptCustomerInvitationResultDto>> AcceptInvitationAsync(
        string token,
        AcceptCustomerInvitationRequest request)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return ApiResponse<AcceptCustomerInvitationResultDto>.Fail("Invalid invitation token.");
        }

        var fullName = (request.FullName ?? string.Empty).Trim();
        var phoneNumber = (request.PhoneNumber ?? string.Empty).Trim();
        var password = request.Password ?? string.Empty;
        var confirmPassword = request.ConfirmPassword ?? string.Empty;

        var validationErrors = new List<string>();
        if (fullName.Length < 2 || fullName.Length > 100)
        {
            validationErrors.Add("Full Name must be between 2 and 100 characters.");
        }

        if (string.IsNullOrWhiteSpace(phoneNumber) || phoneNumber.Length < 7 || phoneNumber.Length > 20)
        {
            validationErrors.Add("Please enter a valid phone number.");
        }

        if (!string.Equals(password, confirmPassword, StringComparison.Ordinal))
        {
            validationErrors.Add("Passwords do not match.");
        }

        PlatformSettingsDto? platformSettings = null;
        if (_platformService != null)
        {
            try { platformSettings = await _platformService.GetPlatformSettingsAsync(); } catch { }
        }

        validationErrors.AddRange(ValidatePasswordPolicy(password, platformSettings));

        if (validationErrors.Count > 0)
        {
            return new ApiResponse<AcceptCustomerInvitationResultDto>
            {
                Success = false,
                Message = validationErrors[0],
                Errors = validationErrors
            };
        }

        var tokenHash = ComputeTokenHash(token.Trim());
        var invitation = await _invitationRepository.GetByTokenHashAsync(tokenHash);
        if (invitation == null)
        {
            return ApiResponse<AcceptCustomerInvitationResultDto>.Fail(
                "This invitation link is invalid or has been replaced.");
        }

        if (!string.IsNullOrWhiteSpace(request.Email) &&
            !string.Equals(request.Email.Trim(), invitation.Email, StringComparison.OrdinalIgnoreCase))
        {
            return ApiResponse<AcceptCustomerInvitationResultDto>.Fail(
                "The registration email must match the invited email address.");
        }

        var nowUtc = DateTime.UtcNow;
        var stateError = ValidateInvitationState(invitation, nowUtc);
        if (stateError != null)
        {
            return ApiResponse<AcceptCustomerInvitationResultDto>.Fail(stateError.Message);
        }

        var tenant = invitation.Tenant ?? await _tenantRepository.GetByIdAsync(invitation.TenantId);
        var tenantName = !string.IsNullOrWhiteSpace(tenant?.Name) ? tenant.Name.Trim() : $"Workspace #{invitation.TenantId}";
        var baseCurrency = tenant?.GetBaseCurrency() ?? "INR";

        int createdUserId = 0;
        int createdCustomerId = 0;

        bool acquiredAndCompleted;
        try
        {
            acquiredAndCompleted = await _invitationRepository.TryConsumeAndCompleteAsync(
                invitation.Id,
                tokenHash,
                nowUtc,
                async lockedInvitation =>
                {
                    var normalizedEmail = lockedInvitation.Email.Trim().ToLowerInvariant();
                    var existingUser = await _userRepository.GetByEmailAsync(normalizedEmail);

                    User portalUser;
                    if (existingUser != null)
                    {
                        if (existingUser.TenantId != lockedInvitation.TenantId ||
                            existingUser.Roles == null ||
                            !existingUser.Roles.Any(r => string.Equals(r, "Customer", StringComparison.OrdinalIgnoreCase)))
                        {
                            throw new InvalidOperationException(
                                "An account with this email already exists in another workspace or role. Multi-tenant customer linking across tenants is not supported.");
                        }

                        var existingTenantCustomer = await _customerRepository.GetByEmailAsync(normalizedEmail, lockedInvitation.TenantId);
                        if (existingTenantCustomer != null)
                        {
                            throw new InvalidOperationException(
                                "A customer account for this email is already active in this workspace.");
                        }

                        portalUser = existingUser;
                    }
                    else
                    {
                        portalUser = new User
                        {
                            Name = fullName,
                            Username = normalizedEmail,
                            Email = normalizedEmail,
                            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                            TenantId = lockedInvitation.TenantId,
                            IdentityType = "Platform",
                            Roles = new List<string> { "Customer" },
                            Permissions = new List<string>(DefaultCustomerPermissions),
                            IsActive = true,
                            Status = "Active",
                            CreatedAtUtc = nowUtc
                        };

                        await _userRepository.AddAsync(portalUser);
                    }

                    var existingCustomer = await _customerRepository.GetByEmailAsync(normalizedEmail, lockedInvitation.TenantId);
                    Customer customerEntity;
                    if (existingCustomer != null)
                    {
                        customerEntity = existingCustomer;
                    }
                    else
                    {
                        var customerCode = await _customerRepository.GetNextCustomerCodeAsync(lockedInvitation.TenantId);
                        customerEntity = new Customer
                        {
                            TenantId = lockedInvitation.TenantId,
                            CustomerCode = customerCode,
                            Name = fullName,
                            Email = normalizedEmail,
                            Phone = phoneNumber,
                            CustomerType = "Individual",
                            Currency = baseCurrency,
                            Status = "Active",
                            CreatedAtUtc = nowUtc,
                            RowVersion = nowUtc
                        };

                        await _customerRepository.AddAsync(customerEntity);
                    }

                    createdUserId = portalUser.Id;
                    createdCustomerId = customerEntity.Id;
                    return (portalUser.Id, customerEntity.Id);
                });
        }
        catch (InvalidOperationException ex)
        {
            return ApiResponse<AcceptCustomerInvitationResultDto>.Fail(ex.Message);
        }

        if (!acquiredAndCompleted)
        {
            var latest = await _invitationRepository.GetByIdAsync(invitation.Id);
            if (latest?.Status == CustomerInvitationStatus.Accepted)
            {
                return ApiResponse<AcceptCustomerInvitationResultDto>.Fail(InvitationUsedMessage);
            }

            if (latest?.Status == CustomerInvitationStatus.Revoked)
            {
                return ApiResponse<AcceptCustomerInvitationResultDto>.Fail(
                    "This invitation has been revoked by your business administrator.");
            }

            if (latest != null && (latest.Status == CustomerInvitationStatus.Expired || latest.ExpiresAtUtc <= DateTime.UtcNow))
            {
                return ApiResponse<AcceptCustomerInvitationResultDto>.Fail(
                    "This invitation has expired. Please request a new invitation from your business administrator.");
            }

            return ApiResponse<AcceptCustomerInvitationResultDto>.Fail(InvitationUsedMessage);
        }

        return ApiResponse<AcceptCustomerInvitationResultDto>.Ok(
            new AcceptCustomerInvitationResultDto
            {
                Success = true,
                Message = "Account created successfully. Please sign in to access the Customer Portal.",
                Email = invitation.Email,
                CustomerId = createdCustomerId,
                UserId = createdUserId,
                TenantId = invitation.TenantId,
                TenantName = tenantName
            },
            "Account created successfully.");
    }

    private static CustomerInvitationValidationDto? ValidateInvitationState(CustomerInvitation invitation, DateTime nowUtc)
    {
        if (invitation.Status == CustomerInvitationStatus.Accepted)
        {
            return new CustomerInvitationValidationDto
            {
                Valid = false,
                Code = "ALREADY_USED",
                Message = InvitationUsedMessage,
                Status = nameof(CustomerInvitationStatus.Accepted),
                Email = invitation.Email
            };
        }

        if (invitation.Status == CustomerInvitationStatus.Revoked)
        {
            return new CustomerInvitationValidationDto
            {
                Valid = false,
                Code = "REVOKED",
                Message = "This invitation has been revoked by the business administrator.",
                Status = nameof(CustomerInvitationStatus.Revoked),
                Email = invitation.Email
            };
        }

        if (invitation.Status == CustomerInvitationStatus.Expired || invitation.ExpiresAtUtc <= nowUtc)
        {
            return new CustomerInvitationValidationDto
            {
                Valid = false,
                Code = "EXPIRED",
                Message = "This invitation has expired. Please contact your business administrator for a new invitation link.",
                Status = nameof(CustomerInvitationStatus.Expired),
                Email = invitation.Email,
                ExpiresAtUtc = invitation.ExpiresAtUtc
            };
        }

        return null;
    }

    private static string GenerateSecureToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .Replace("+", "-")
            .Replace("/", "_")
            .TrimEnd('=');
    }

    public static string ComputeTokenHash(string rawToken)
    {
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(hashBytes);
    }

    private static bool IsValidEmailFormat(string email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 256) return false;
        try
        {
            var addr = new MailAddress(email);
            return string.Equals(addr.Address, email, StringComparison.OrdinalIgnoreCase) &&
                   email.Contains('.');
        }
        catch
        {
            return false;
        }
    }

    private static List<string> ValidatePasswordPolicy(string password, PlatformSettingsDto? settings)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(password))
        {
            errors.Add("Password is required.");
            return errors;
        }

        var minLength = settings?.PasswordMinLength ?? 8;
        var requireDigit = settings?.RequireDigit ?? true;
        var requireSpecial = settings?.RequireSpecialChar ?? true;

        if (password.Length < minLength)
        {
            errors.Add($"Password must be at least {minLength} characters.");
        }

        if (!password.Any(char.IsUpper))
        {
            errors.Add("Password must contain at least one uppercase letter.");
        }

        if (!password.Any(char.IsLower))
        {
            errors.Add("Password must contain at least one lowercase letter.");
        }

        if (requireDigit && !password.Any(char.IsDigit))
        {
            errors.Add("Password must contain at least one number.");
        }

        if (requireSpecial && !password.Any(c => !char.IsLetterOrDigit(c)))
        {
            errors.Add("Password must contain at least one special character.");
        }

        return errors;
    }

    private static CustomerInvitationDto MapToDto(CustomerInvitation invitation, string? tenantName, DateTime nowUtc)
    {
        var isExpired = invitation.Status == CustomerInvitationStatus.Pending && invitation.ExpiresAtUtc <= nowUtc;
        var effectiveStatus = isExpired ? nameof(CustomerInvitationStatus.Expired) : invitation.Status.ToString();

        return new CustomerInvitationDto
        {
            Id = invitation.Id,
            TenantId = invitation.TenantId,
            TenantName = !string.IsNullOrWhiteSpace(tenantName) ? tenantName.Trim() : $"Workspace #{invitation.TenantId}",
            CustomerName = invitation.CustomerName,
            Email = invitation.Email,
            PhoneNumber = invitation.PhoneNumber,
            Status = effectiveStatus,
            ExpiresAtUtc = invitation.ExpiresAtUtc,
            AcceptedAtUtc = invitation.AcceptedAtUtc,
            RevokedAtUtc = invitation.RevokedAtUtc,
            CreatedAtUtc = invitation.CreatedAtUtc,
            CustomerId = invitation.CustomerId,
            AcceptedByUserId = invitation.AcceptedByUserId,
            IsExpired = isExpired || invitation.Status == CustomerInvitationStatus.Expired
        };
    }

    private static string BuildInvitationEmailHtml(
        string tenantName,
        string customerName,
        string rawToken,
        DateTime expiresAtUtc)
    {
        var baseUrl = AppUrlResolver.GetFrontendBaseUrl().TrimEnd('/');
        var acceptUrl = $"{baseUrl}/accept-invitation/{Uri.EscapeDataString(rawToken)}";
        var encodedTenant = WebUtility.HtmlEncode(tenantName);
        var encodedCustomer = WebUtility.HtmlEncode(customerName);
        var encodedUrl = WebUtility.HtmlEncode(acceptUrl);
        var expiryText = $"{expiresAtUtc:yyyy-MM-dd HH:mm} UTC (valid for 48 hours)";

        return $"""
            <div style="font-family: Arial, Helvetica, sans-serif; color: #231914; max-width: 600px; margin: 0 auto; padding: 24px; background: #FAF4EC; border: 1px solid #E7DBCD; border-radius: 12px;">
              <h2 style="margin: 0 0 12px; color: #65442E;">You are invited to join IBMS Customer Portal</h2>
              <p style="margin: 0 0 12px;">Hello {encodedCustomer},</p>
              <p style="margin: 0 0 16px;">
                <strong>{encodedTenant}</strong> has invited you to create your IBMS Customer Portal account so you can browse products and services, submit purchase requests, review quotations, and pay invoices online.
              </p>
              <p style="margin: 24px 0;">
                <a href="{encodedUrl}" style="display: inline-block; padding: 12px 24px; background: #65442E; color: #FFFFFF; text-decoration: none; font-weight: bold; border-radius: 8px;">
                  Accept Invitation
                </a>
              </p>
              <p style="margin: 0 0 8px; font-size: 13px; color: #6B5B51;">
                This invitation link is single-use and will expire on <strong>{WebUtility.HtmlEncode(expiryText)}</strong>.
              </p>
              <p style="margin: 0 0 8px; font-size: 13px; color: #6B5B51;">
                After completing your registration, sign in with your invited email and chosen password to access your Customer Portal.
              </p>
              <p style="margin: 16px 0 0; font-size: 12px; color: #7D6E66; word-break: break-all;">
                If the button does not work, copy and paste this link into your browser:<br />
                <a href="{encodedUrl}" style="color: #65442E;">{encodedUrl}</a>
              </p>
            </div>
            """;
    }
}

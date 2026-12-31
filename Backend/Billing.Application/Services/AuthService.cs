using Billing.Application.Common;

using Billing.Application.Interfaces;

using Billing.Contracts;

using Billing.Contracts.Platform;

using Billing.Domain.Entities;

using System.Collections.Concurrent;
using System.Security.Cryptography;

using System.Text.RegularExpressions;



namespace Billing.Application;



public class AuthService

{

    private readonly IUserRepository _userRepository;

    private readonly IUserSessionRepository _userSessionRepository;

    private readonly IJwtTokenService _jwtTokenService;

    private readonly JwtSettings _jwtSettings;

    private readonly ITenantRepository? _tenantRepository;

    private readonly IPlatformAdministrationService? _platformService;

    private readonly ITenantProvisioningService? _tenantProvisioningService;

    private readonly ICustomerRepository? _customerRepository;

    private readonly IRoleRepository? _roleRepository;



    // Temporary OTP storage

    private static readonly Dictionary<string, (string Otp, DateTime Expiry)>

        _otpStore = new();



    // Stores emails whose OTP was successfully verified

    private static readonly HashSet<string> _verifiedEmails = new();

    // Temporary OTP and verified-email storage (account self-registration)
    private static readonly ConcurrentDictionary<string, (string Otp, DateTime Expiry)>
        _registrationOtpStore = new(StringComparer.OrdinalIgnoreCase);

    private static readonly ConcurrentDictionary<string, DateTime>
        _verifiedRegistrationEmails = new(StringComparer.OrdinalIgnoreCase);

    private sealed record ProfileEmailChangeOtpEntry(string Otp, DateTime Expiry, int FailedAttempts);
    private static readonly ConcurrentDictionary<string, ProfileEmailChangeOtpEntry>
        _profileEmailChangeOtpStore = new(StringComparer.OrdinalIgnoreCase);

    public AuthService(

        IUserRepository userRepository,

        IUserSessionRepository userSessionRepository,

        IJwtTokenService jwtTokenService,

        JwtSettings jwtSettings,

        ITenantRepository? tenantRepository = null,

        IPlatformAdministrationService? platformService = null,

        ITenantProvisioningService? tenantProvisioningService = null,

        ICustomerRepository? customerRepository = null,

        IRoleRepository? roleRepository = null)

    {

        _userRepository = userRepository;

        _userSessionRepository = userSessionRepository;

        _jwtTokenService = jwtTokenService;

        _jwtSettings = jwtSettings;

        _tenantRepository = tenantRepository;

        _platformService = platformService;

        _tenantProvisioningService = tenantProvisioningService;

        _customerRepository = customerRepository;

        _roleRepository = roleRepository;

    }

    // SEND REGISTRATION OTP
    public async Task<(bool Success, string Message, string? Otp)> SendRegistrationOtpAsync(string email)
    {
        PlatformSettingsDto? settings = null;
        if (_platformService != null)
        {
            try
            {
                settings = await _platformService.GetPlatformSettingsAsync();
            }
            catch { }
        }

        if (settings != null && !settings.AllowSelfRegistration)
        {
            return (false, "Self-registration is currently disabled by platform policy.", null);
        }

        var emailErrors = ValidateEmail(email);
        if (emailErrors.Any())
        {
            return (false, emailErrors.First(), null);
        }

        var normalizedEmail = email.Trim().ToLowerInvariant();
        var existingUser = await _userRepository.GetByEmailAsync(normalizedEmail);
        if (existingUser != null)
        {
            var existingMessage = string.Equals(existingUser.Status, "PendingApproval", StringComparison.OrdinalIgnoreCase)
                ? "This email is already registered and awaiting SuperAdmin approval."
                : "Email already registered";
            return (false, existingMessage, null);
        }

        var otp = RandomNumberGenerator
            .GetInt32(100000, 1000000)
            .ToString();

        _registrationOtpStore[normalizedEmail] = (otp, DateTime.UtcNow.AddMinutes(10));
        _verifiedRegistrationEmails.TryRemove(normalizedEmail, out _);

        return (true, "OTP generated", otp);
    }

    // VERIFY REGISTRATION OTP
    public bool VerifyRegistrationOtp(string email, string otp)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(otp))
        {
            return false;
        }

        var normalizedEmail = email.Trim().ToLowerInvariant();
        var normalizedOtp = otp.Trim();

        if (!_registrationOtpStore.TryGetValue(normalizedEmail, out var storedOtp))
        {
            return false;
        }

        if (DateTime.UtcNow > storedOtp.Expiry)
        {
            _registrationOtpStore.TryRemove(normalizedEmail, out _);
            return false;
        }

        if (!string.Equals(storedOtp.Otp, normalizedOtp, StringComparison.Ordinal))
        {
            return false;
        }

        _registrationOtpStore.TryRemove(normalizedEmail, out _);
        _verifiedRegistrationEmails[normalizedEmail] = DateTime.UtcNow.AddMinutes(30);
        return true;
    }



    // REGISTER

    public async Task<LoginResponse> Register(RegisterRequest request)

    {

        PlatformSettingsDto? settings = null;

        if (_platformService != null)

        {

            try

            {

                settings = await _platformService.GetPlatformSettingsAsync();

            }

            catch { }

        }



        if (settings != null && !settings.AllowSelfRegistration)

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Self-registration is currently disabled by platform policy."

            };

        }



        var errors = new List<string>();



        // Collect Name validation errors

        errors.AddRange(ValidateName(request.Name));

        if (string.IsNullOrWhiteSpace(request.CompanyName))
        {
            errors.Add("Company name is required");
        }
        else
        {
            var trimmedCompany = request.CompanyName.Trim();
            if (trimmedCompany.Length < 2)
            {
                errors.Add("Company name must be at least 2 characters");
            }
            else if (trimmedCompany.Length > 150)
            {
                errors.Add("Company name cannot exceed 150 characters");
            }
            else if (!Regex.IsMatch(trimmedCompany, @"^[\p{L}\p{M}0-9\s\-'.,()&]+$"))
            {
                errors.Add("Company Name can only contain letters, numbers, spaces, hyphens, apostrophes, periods, commas, parentheses, and ampersands.");
            }
        }

        // Collect Email validation errors

        errors.AddRange(ValidateEmail(request.Email));



        // Check passwords match

        if (request.Password != request.ConfirmPassword)

        {

            errors.Add("Passwords do not match");

        }



        // Collect Password validation errors

        errors.AddRange(ValidatePassword(request.Password, settings));



        // Return all validation errors together

        if (errors.Any())

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Validation failed",

                Errors = errors

            };

        }



        var email = request.Email.Trim().ToLower();

        var isEmailVerified = _verifiedRegistrationEmails.TryGetValue(email, out var verifiedUntil) &&
                              verifiedUntil >= DateTime.UtcNow;

        if (!isEmailVerified && !string.IsNullOrWhiteSpace(request.Otp))
        {
            isEmailVerified = VerifyRegistrationOtp(email, request.Otp);
        }

        if (!isEmailVerified)
        {
            _verifiedRegistrationEmails.TryRemove(email, out _);
            return new LoginResponse
            {
                Success = false,
                Message = "Please verify your email address with OTP before creating an account."
            };
        }

        var existingUser =

            await _userRepository.GetByEmailAsync(email);



        if (existingUser != null)

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Email already registered",

                Errors = new List<string>

                {

                    "This email is already registered"

                }

            };

        }



        var trimmedCompanyName = request.CompanyName.Trim();
        int? assignedTenantId = 1;
        Tenant? pendingTenant = null;

        if (_tenantRepository != null && !string.IsNullOrWhiteSpace(trimmedCompanyName))
        {
            var tenantCode = await GenerateUniqueTenantCodeAsync(trimmedCompanyName);
            pendingTenant = new Tenant
            {
                Name = trimmedCompanyName,
                TenantCode = tenantCode,
                CompanyEmail = email,
                Status = "PendingApproval",
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            };
            await _tenantRepository.CreateAsync(pendingTenant);
            assignedTenantId = pendingTenant.Id > 0 ? pendingTenant.Id : null;
        }

        var user = new User

        {

            Name = request.Name.Trim(),

            Username = email,

            Email = email,

            PasswordHash =

                BCrypt.Net.BCrypt.HashPassword(request.Password),

            TenantId = assignedTenantId,
            Tenant = pendingTenant,

            ApplicationId = _jwtSettings.ApplicationId,

            IdentityType = "SelfRegistered",

            Roles = new List<string> { "TenantAdmin" },

            Permissions = new List<string> { "billing.view", "billing.create" },

            Status = "PendingApproval",

            CreatedAtUtc = DateTime.UtcNow

        };



        await _userRepository.AddAsync(user);

        _verifiedRegistrationEmails.TryRemove(email, out _);
        _registrationOtpStore.TryRemove(email, out _);

        return new LoginResponse

        {

            Success = true,

            Message = "Account created successfully. SuperAdmin permission is required before you can log in.",

            AccessToken = null,

            Errors = null

        };

    }

    private async Task<string> GenerateUniqueTenantCodeAsync(string companyName)
    {
        var baseSlug = Regex.Replace(companyName.Trim().ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
        if (string.IsNullOrWhiteSpace(baseSlug) || baseSlug.Length < 2)
        {
            baseSlug = "company";
        }
        if (baseSlug.Length > 52)
        {
            baseSlug = baseSlug[..52].TrimEnd('-');
        }

        var candidate = baseSlug;
        var suffix = 2;
        while (_tenantRepository != null && await _tenantRepository.ExistsByCodeAsync(candidate))
        {
            candidate = $"{baseSlug}-{suffix}";
            suffix++;
        }

        return candidate;
    }



    // LOGIN

    public async Task<LoginResponse> Login(

        LoginRequest request,

        string? ipAddress = null,

        string? userAgent = null,

        string? deviceInfo = null)

    {

        var identifier = request.Email.Trim().ToLower();



        if (string.IsNullOrWhiteSpace(identifier) || string.IsNullOrWhiteSpace(request.Password))

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Email and password are required"

            };

        }



        var user = await _userRepository.GetByEmailOrUsernameAsync(identifier);



        if (user == null)

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Invalid credentials"

            };

        }



        if (string.Equals(user.Status, "PendingApproval", StringComparison.OrdinalIgnoreCase))
        {
            return new LoginResponse
            {
                Success = false,
                Message = "Your account is awaiting SuperAdmin approval. You can sign in once SuperAdmin grants permission."
            };
        }

        if (string.Equals(user.Status, "Rejected", StringComparison.OrdinalIgnoreCase))
        {
            return new LoginResponse
            {
                Success = false,
                Message = "Your registration request was declined by SuperAdmin. Contact platform support for assistance."
            };
        }

        if (!user.IsActive)

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Account is inactive or disabled"

            };

        }



        var isTenantAccountInactive = false;
        if (user.TenantId.HasValue)
        {
            var tenantObj = user.Tenant ?? (_tenantRepository != null ? await _tenantRepository.GetByIdAsync(user.TenantId.Value) : null);
            if (tenantObj != null)
            {
                isTenantAccountInactive = !tenantObj.IsActive ||
                    string.Equals(tenantObj.Status, "Inactive", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tenantObj.Status, "Suspended", StringComparison.OrdinalIgnoreCase);
            }
        }
        else if (user.Tenant != null)
        {
            isTenantAccountInactive = !user.Tenant.IsActive ||
                string.Equals(user.Tenant.Status, "Inactive", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(user.Tenant.Status, "Suspended", StringComparison.OrdinalIgnoreCase);
        }

        if (isTenantAccountInactive)
        {
            return new LoginResponse
            {
                Success = false,
                Message = "Company account is inactive or suspended"
            };
        }


        var passwordCorrect =

            BCrypt.Net.BCrypt.Verify(

                request.Password,

                user.PasswordHash

            );



        if (!passwordCorrect)

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Invalid credentials"

            };

        }



        PlatformSettingsDto? settings = null;

        if (_platformService != null)

        {

            try

            {

                settings = await _platformService.GetPlatformSettingsAsync();

            }

            catch { }

        }



        if (settings != null && settings.MaintenanceMode)

        {

            var isSuperAdmin = user.Roles.Any(r => string.Equals(r, "SuperAdmin", StringComparison.OrdinalIgnoreCase));

            if (!isSuperAdmin)

            {

                return new LoginResponse

                {

                    Success = false,

                    Message = "Platform is currently undergoing maintenance. Only Super Administrators may access the system at this time."

                };

            }

        }



        var utcNow = DateTime.UtcNow;



        // 1. Generate Refresh Token & hash it

        var rawRefreshToken = _jwtTokenService.GenerateRefreshToken();

        var refreshTokenHash = _jwtTokenService.HashRefreshToken(rawRefreshToken);

        var refreshExpiresAtUtc = utcNow.AddDays(_jwtSettings.RefreshTokenExpirationDays);

        var sessionExpiresAtUtc = SessionPolicy.ComputeSessionExpiryUtc(settings, _jwtSettings, utcNow);



        // 2. Persist session in DB

        var session = new UserSession

        {

            UserId = user.Id,

            RefreshTokenHash = refreshTokenHash,

            RefreshTokenExpiresAtUtc = refreshExpiresAtUtc,

            SessionExpiresAtUtc = sessionExpiresAtUtc,

            IsRevoked = false,

            CreatedAtUtc = DateTime.UtcNow,

            LastActivityAtUtc = DateTime.UtcNow,

            UserAgent = userAgent,

            DeviceInfo = deviceInfo ?? ParseDeviceInfo(userAgent)

        };



        await _userSessionRepository.CreateSessionAsync(session);

        await HydrateCustomerPortalContextAsync(user);

        // 3. Generate JWT Access Token with claims

        var (accessToken, accessExpiresAtUtc) = _jwtTokenService.GenerateAccessToken(user, session.Id);



        var primaryRole = user.Roles.FirstOrDefault() ?? "Customer";

        var claimsDto = new UserClaimsDto

        {

            UserId = user.Id,

            CustomerId = user.CustomerId,

            Name = user.Name,

            Username = user.Username,

            Email = user.Email,

            TenantId = user.TenantId?.ToString(),

            TenantCode = user.Tenant?.TenantCode,

            TenantName = user.Tenant?.Name,

            TenantCompanyEmail = user.Tenant?.CompanyEmail,

            TenantPhone = user.Tenant?.Phone,

            TenantTaxId = user.Tenant?.TaxId,

            TenantAddress = user.Tenant?.Address,

            Role = primaryRole,

            ApplicationId = user.ApplicationId,

            Roles = user.Roles,

            Permissions = user.Permissions,

            SessionId = session.Id

        };



        return new LoginResponse

        {

            Success = true,

            Message = "Login successful",

            AccessToken = accessToken,

            RefreshToken = rawRefreshToken,

            TokenType = "Bearer",

            ExpiresAtUtc = accessExpiresAtUtc,

            RefreshTokenExpiresAtUtc = refreshExpiresAtUtc,

            User = claimsDto

        };

    }



    // REFRESH TOKEN (Rotation & Reuse Detection)

    public async Task<LoginResponse> RefreshTokenAsync(

        string refreshToken,

        string? ipAddress = null,

        string? userAgent = null,

        string? deviceInfo = null,

        bool preserveLastActivity = false)

    {

        if (string.IsNullOrWhiteSpace(refreshToken))

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Refresh token is required"

            };

        }



        var tokenHash = _jwtTokenService.HashRefreshToken(refreshToken);

        var session = await _userSessionRepository.GetByTokenHashAsync(tokenHash);



        if (session == null)

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Invalid refresh token"

            };

        }



        // Detect Reuse of Revoked Token -> Revoke all sessions for this user!

        if (session.IsRevoked)

        {

            await _userSessionRepository.RevokeAllUserSessionsAsync(

                session.UserId,

                "Security Alert: Revoked refresh token reuse detected"

            );



            return new LoginResponse

            {

                Success = false,

                Message = "Security alert: Revoked refresh token reuse detected. All active sessions have been terminated."

            };

        }



        // Check if refresh token has expired

        if (session.RefreshTokenExpiresAtUtc <= DateTime.UtcNow)

        {

            await _userSessionRepository.RevokeSessionAsync(session.Id, "Refresh token expired");



            return new LoginResponse

            {

                Success = false,

                Message = "Refresh token has expired. Please login again."

            };

        }



        // Check absolute session expiration

        if (session.SessionExpiresAtUtc <= DateTime.UtcNow)

        {

            await _userSessionRepository.RevokeSessionAsync(session.Id, "Session lifetime expired");



            return new LoginResponse

            {

                Success = false,

                Message = "Session has expired. Please login again."

            };

        }



        PlatformSettingsDto? settings = null;

        if (_platformService != null)

        {

            try

            {

                settings = await _platformService.GetPlatformSettingsAsync();

            }

            catch { }

        }



        var inactivityTimeoutMinutes = SessionPolicy.ResolveInactivityTimeoutMinutes(settings, _jwtSettings);



        // Check inactivity timeout

        var utcNow = DateTime.UtcNow;

        var minutesSinceLastActivity = (utcNow - session.LastActivityAtUtc).TotalMinutes;

        if (inactivityTimeoutMinutes > 0 && minutesSinceLastActivity > inactivityTimeoutMinutes)

        {

            await _userSessionRepository.RevokeSessionAsync(session.Id, "Inactivity timeout exceeded");



            return new LoginResponse

            {

                Success = false,

                Message = "Session expired due to inactivity. Please login again."

            };

        }



        var user = await _userRepository.GetByIdAsync(session.UserId);

        if (user == null || !user.IsActive)

        {

            await _userSessionRepository.RevokeSessionAsync(session.Id, "User deactivated or not found");



            return new LoginResponse

            {

                Success = false,

                Message = "User is not active"

            };

        }



        var isTenantAccountInactive = false;
        if (user.TenantId.HasValue)
        {
            var tenantObj = user.Tenant ?? (_tenantRepository != null ? await _tenantRepository.GetByIdAsync(user.TenantId.Value) : null);
            if (tenantObj != null)
            {
                isTenantAccountInactive = !tenantObj.IsActive ||
                    string.Equals(tenantObj.Status, "Inactive", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tenantObj.Status, "Suspended", StringComparison.OrdinalIgnoreCase);
            }
        }
        else if (user.Tenant != null)
        {
            isTenantAccountInactive = !user.Tenant.IsActive ||
                string.Equals(user.Tenant.Status, "Inactive", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(user.Tenant.Status, "Suspended", StringComparison.OrdinalIgnoreCase);
        }

        if (isTenantAccountInactive)
        {
            await _userSessionRepository.RevokeSessionAsync(session.Id, "Company account is suspended or inactive");

            return new LoginResponse
            {
                Success = false,
                Message = "Company account is inactive or suspended"
            };
        }


        // Token Rotation: Generate new Refresh Token and revoke old one

        var newRawRefreshToken = _jwtTokenService.GenerateRefreshToken();

        var newRefreshTokenHash = _jwtTokenService.HashRefreshToken(newRawRefreshToken);



        // Revoke the old token and link to the replacement

        await _userSessionRepository.RevokeSessionAsync(

            session.Id,

            "Rotated via refresh token",

            newRefreshTokenHash

        );



        // Create new session entry for rotation

        var refreshUtcNow = DateTime.UtcNow;

        var refreshExpiresAtUtc = refreshUtcNow.AddDays(_jwtSettings.RefreshTokenExpirationDays);

        var sessionExpiresAtUtc = SessionPolicy.ComputeSessionExpiryUtc(settings, _jwtSettings, refreshUtcNow);



        var newSession = new UserSession

        {

            UserId = user.Id,

            RefreshTokenHash = newRefreshTokenHash,

            RefreshTokenExpiresAtUtc = refreshExpiresAtUtc,

            SessionExpiresAtUtc = sessionExpiresAtUtc,

            IsRevoked = false,

            CreatedAtUtc = refreshUtcNow,

            LastActivityAtUtc = preserveLastActivity ? session.LastActivityAtUtc : refreshUtcNow,

            UserAgent = userAgent ?? session.UserAgent,

            DeviceInfo = deviceInfo ?? session.DeviceInfo

        };



        await _userSessionRepository.CreateSessionAsync(newSession);

        await HydrateCustomerPortalContextAsync(user);

        // Generate new JWT Access Token

        var (newAccessToken, accessExpiresAtUtc) = _jwtTokenService.GenerateAccessToken(user, newSession.Id);



        var claimsDto = new UserClaimsDto

        {

            UserId = user.Id,

            CustomerId = user.CustomerId,

            Name = user.Name,

            Username = user.Username,

            Email = user.Email,

            TenantId = user.TenantId?.ToString(),

            TenantCode = user.Tenant?.TenantCode,

            TenantName = user.Tenant?.Name,

            TenantCompanyEmail = user.Tenant?.CompanyEmail,

            TenantPhone = user.Tenant?.Phone,

            TenantTaxId = user.Tenant?.TaxId,

            TenantAddress = user.Tenant?.Address,

            Role = user.Roles.FirstOrDefault() ?? "User",

            ApplicationId = user.ApplicationId,

            Roles = user.Roles,

            Permissions = user.Permissions,

            SessionId = newSession.Id

        };



        return new LoginResponse

        {

            Success = true,

            Message = "Token refreshed successfully",

            AccessToken = newAccessToken,

            RefreshToken = newRawRefreshToken,

            TokenType = "Bearer",

            ExpiresAtUtc = accessExpiresAtUtc,

            RefreshTokenExpiresAtUtc = refreshExpiresAtUtc,

            User = claimsDto

        };

    }



    // LOGOUT (Current session)

    public async Task<LoginResponse> LogoutAsync(string? refreshToken, int? sessionId = null)

    {

        if (!string.IsNullOrWhiteSpace(refreshToken))

        {

            var tokenHash = _jwtTokenService.HashRefreshToken(refreshToken);

            var session = await _userSessionRepository.GetByTokenHashAsync(tokenHash);

            if (session != null)

            {

                await _userSessionRepository.RevokeSessionAsync(session.Id, "User logged out");

                return new LoginResponse

                {

                    Success = true,

                    Message = "Logged out successfully"

                };

            }

        }



        if (sessionId.HasValue)

        {

            var session = await _userSessionRepository.GetByIdAsync(sessionId.Value);

            if (session != null)

            {

                await _userSessionRepository.RevokeSessionAsync(sessionId.Value, "User logged out");

                return new LoginResponse

                {

                    Success = true,

                    Message = "Logged out successfully"

                };

            }

        }



        return new LoginResponse

        {

            Success = false,

            Message = "Session was already closed or not found"

        };

    }



    // LOGOUT ALL (All active devices / sessions)

    public async Task<LoginResponse> LogoutAllAsync(int userId)

    {

        await _userSessionRepository.RevokeAllUserSessionsAsync(

            userId,

            "User logged out from all active sessions/devices"

        );



        return new LoginResponse

        {

            Success = true,

            Message = "Successfully logged out from all active devices and sessions"

        };

    }



    // GET USER SESSIONS

    public async Task<List<UserSessionDto>> GetUserSessionsAsync(int userId)

    {

        var sessions = await _userSessionRepository.GetAllSessionsByUserIdAsync(userId);



        return sessions.Select(s => new UserSessionDto

        {

            SessionId = s.Id,

            UserId = s.UserId,

            LoginTimeUtc = s.CreatedAtUtc,

            LastActivityAtUtc = s.LastActivityAtUtc,

            LogoutAtUtc = s.LogoutAtUtc,

            SessionExpiresAtUtc = s.SessionExpiresAtUtc,

            IsRevoked = s.IsRevoked,

            IsActive = !s.IsRevoked && s.RefreshTokenExpiresAtUtc > DateTime.UtcNow && s.SessionExpiresAtUtc > DateTime.UtcNow,

            RevocationReason = s.RevocationReason,

            UserAgent = s.UserAgent,

            DeviceInfo = s.DeviceInfo

        }).ToList();

    }



    // GET USER PROFILE / CLAIMS

    public async Task<UserClaimsDto?> GetUserProfileAsync(int userId, int? sessionId = null)

    {

        var user = await _userRepository.GetByIdAsync(userId);

        if (user == null)

            return null;



        var primaryRole = user.Roles.FirstOrDefault() ?? "Customer";

        return new UserClaimsDto

        {

            UserId = user.Id,

            Name = user.Name,

            Username = user.Username,

            Email = user.Email,

            TenantId = user.TenantId?.ToString(),

            TenantCode = user.Tenant?.TenantCode,

            TenantName = user.Tenant?.Name,

            TenantCompanyEmail = user.Tenant?.CompanyEmail,

            TenantPhone = user.Tenant?.Phone,

            TenantTaxId = user.Tenant?.TaxId,

            TenantAddress = user.Tenant?.Address,

            Role = primaryRole,

            ApplicationId = user.ApplicationId,

            Roles = user.Roles,

            Permissions = user.Permissions,

            SessionId = sessionId

        };

    }



    private static string ParseDeviceInfo(string? userAgent)

    {

        if (string.IsNullOrWhiteSpace(userAgent))

            return "Unknown Device";



        if (userAgent.Contains("Mobile", StringComparison.OrdinalIgnoreCase))

            return "Mobile Browser";

        if (userAgent.Contains("Windows", StringComparison.OrdinalIgnoreCase))

            return "Windows Desktop";

        if (userAgent.Contains("Macintosh", StringComparison.OrdinalIgnoreCase))

            return "macOS Desktop";

        if (userAgent.Contains("Linux", StringComparison.OrdinalIgnoreCase))

            return "Linux Client";



        return "Web Client";

    }



    // FORGOT PASSWORD

    public async Task<string?> ForgotPassword(ForgotPasswordRequest request)

    {

        var email = request.Email.Trim().ToLower();



        var user = await _userRepository.GetByEmailAsync(email);



        if (user == null)

        {

            return null;

        }



        var otp = RandomNumberGenerator

            .GetInt32(100000, 1000000)

            .ToString();



        // OTP valid for 10 minutes

        _otpStore[email] =

            (otp, DateTime.UtcNow.AddMinutes(10));



        // Remove previous verification if requesting a new OTP

        _verifiedEmails.Remove(email);



        return otp;

    }



    // VERIFY OTP

    public bool VerifyOtp(string email, string otp)

    {

        email = email.Trim().ToLower();



        if (!_otpStore.TryGetValue(email, out var storedOtp))

        {

            return false;

        }



        // Check OTP expiry

        if (DateTime.UtcNow > storedOtp.Expiry)

        {

            _otpStore.Remove(email);

            return false;

        }



        // Check OTP

        if (storedOtp.Otp != otp)

        {

            return false;

        }



        // OTP verified successfully

        _otpStore.Remove(email);

        _verifiedEmails.Add(email);



        return true;

    }



    // RESET PASSWORD

    public async Task<LoginResponse> ResetPassword(

        ResetPasswordRequest request)

    {

        PlatformSettingsDto? settings = null;

        if (_platformService != null)

        {

            try { settings = await _platformService.GetPlatformSettingsAsync(); } catch { }

        }



        var email = request.Email.Trim().ToLower();



        // Check whether OTP was verified

        if (!_verifiedEmails.Contains(email))

        { 

            return new LoginResponse

            {

                Success = false,

                Message = "Please verify OTP first"

            };

        }



        var errors = new List<string>();



        // Check passwords match

        if (request.NewPassword != request.ConfirmPassword)

        {

            errors.Add("Passwords do not match");

        }



        // Collect all password validation errors

        errors.AddRange(

            ValidatePassword(request.NewPassword, settings)

        );



        // Return all validation errors together

        if (errors.Any())

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Validation failed",

                Errors = errors

            };

        }



        var user =

            await _userRepository.GetByEmailAsync(email);



        if (user == null)

        {

            return new LoginResponse

            {

                Success = false,

                Message = "User not found"

            };

        }



        // Hash and update password

        user.PasswordHash =

            BCrypt.Net.BCrypt.HashPassword(

                request.NewPassword

            );



        await _userRepository.UpdateAsync(user);



        // Remove verification after successful password reset

        _verifiedEmails.Remove(email);



        return new LoginResponse

        {

            Success = true,

            Message = "Password reset successful",

            Errors = null

        };

    }



    // NAME VALIDATION

    private List<string> ValidateName(string name)

    {

        var errors = new List<string>();



        if (string.IsNullOrWhiteSpace(name))

        {

            errors.Add("Name is required");

            return errors;

        }



        if (name.Trim().Length < 2)

        {

            errors.Add("Name must be at least 2 characters");

        }



        if (!name.All(ch =>

            char.IsLetter(ch) || char.IsWhiteSpace(ch)))

        {

            errors.Add("Name can contain only letters");

        }



        return errors;

    }



    // EMAIL VALIDATION

    private List<string> ValidateEmail(string email)

    {

        var errors = new List<string>();



        if (string.IsNullOrWhiteSpace(email))

        {

            errors.Add("Email is required");

            return errors;

        }



        var emailPattern =

            @"^[^@\s]+@[^@\s]+\.[^@\s]+$";



        if (!Regex.IsMatch(email, emailPattern))

        {

            errors.Add(

                "Please enter a valid email address"

            );

        }



        return errors;

    }



    // PASSWORD VALIDATION

    private List<string> ValidatePassword(string password, PlatformSettingsDto? settings = null)

    {

        var errors = new List<string>();



        if (string.IsNullOrWhiteSpace(password))

        {

            errors.Add("Password is required");

            return errors;

        }



        var minLength = settings?.PasswordMinLength ?? 8;

        var requireDigit = settings?.RequireDigit ?? true;

        var requireSpecial = settings?.RequireSpecialChar ?? true;



        if (password.Length < minLength)

        {

            errors.Add(

                $"Password must be at least {minLength} characters"

            );

        }



        if (!password.Any(char.IsUpper))

        {

            errors.Add(

                "Password must contain at least one uppercase letter"

            );

        }



        if (!password.Any(char.IsLower))

        {

            errors.Add(

                "Password must contain at least one lowercase letter"

            );

        }



        if (requireDigit && !password.Any(char.IsDigit))

        {

            errors.Add(

                "Password must contain at least one number"

            );

        }



        if (requireSpecial && !password.Any(ch => !char.IsLetterOrDigit(ch)))

        {

            errors.Add(

                "Password must contain at least one special character"

            );

        }



        return errors;

    }



    // REGISTER COMPANY (Onboard new Tenant and Company Owner)

    public async Task<LoginResponse> RegisterCompanyAsync(RegisterCompanyRequest request)

    {

        PlatformSettingsDto? settings = null;

        if (_platformService != null)

        {

            try { settings = await _platformService.GetPlatformSettingsAsync(); } catch { }

        }



        if (settings != null && !settings.AllowSelfRegistration)

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Self-registration is currently disabled by platform policy."

            };

        }



        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(request.CompanyName))

            errors.Add("Company name is required");

        if (string.IsNullOrWhiteSpace(request.TenantCode))

            errors.Add("Tenant code is required");

        errors.AddRange(ValidateName(request.OwnerName));

        errors.AddRange(ValidateEmail(request.Email));

        errors.AddRange(ValidatePassword(request.Password, settings));



        if (errors.Any())

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Validation failed",

                Errors = errors

            };

        }



        var normalizedCode = request.TenantCode.Trim().ToLower();

        if (_tenantRepository != null && await _tenantRepository.ExistsByCodeAsync(normalizedCode))

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Company tenant code is already taken"

            };

        }



        var existingUser = await _userRepository.GetByEmailAsync(request.Email);

        if (existingUser != null)

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Email already registered"

            };

        }



        var tenant = new Tenant

        {

            Name = request.CompanyName.Trim(),

            TenantCode = normalizedCode,

            CompanyEmail = request.Email.Trim().ToLower(),

            Phone = request.Phone,

            TaxId = request.TaxId,

            Address = request.Address,

            IsActive = true,

            CreatedAtUtc = DateTime.UtcNow

        };



        if (_tenantRepository != null)

        {

            await _tenantRepository.CreateAsync(tenant);

        }

        if (_tenantProvisioningService != null && tenant.Id > 0)

        {

            try

            {

                await _tenantProvisioningService.ProvisionTenantDefaultsAsync(tenant.Id);

            }

            catch

            {

                // Provisioning errors should not fail company registration

            }

        }



        var owner = new User

        {

            Name = request.OwnerName.Trim(),

            Username = request.Email.Trim().ToLower(),

            Email = request.Email.Trim().ToLower(),

            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),

            TenantId = tenant.Id > 0 ? tenant.Id : null,

            Tenant = tenant,

            Roles = new List<string> { "TenantAdmin" },

            Permissions = new List<string>

            {

                "users.view", "users.create", "users.edit", "users.delete", "users.assign",

                "roles.view", "roles.manage",

                "billing.view", "billing.create", "billing.admin",

                "invoices.view", "invoices.create", "invoices.edit", "invoices.delete", "invoices.manage", "invoices.approve",

                "quotations.view", "quotations.create", "quotations.edit", "quotations.delete", "quotations.manage", "quotations.approve",

                "payments.view", "payments.create", "payments.manage", "payments.refund",

                "customers.view", "customers.create", "customers.edit", "customers.delete", "customers.manage",

                "products.view", "products.create", "products.edit", "products.delete", "products.manage",

                "creditnotes.view", "creditnotes.create", "creditnotes.edit", "creditnotes.delete", "creditnotes.manage", "creditnotes.approve",

                "settings.view", "settings.manage", "integrations.manage",

                "reports.view", "audit.view"

            },

            IsActive = true,

            CreatedAtUtc = DateTime.UtcNow

        };



        await _userRepository.AddAsync(owner);



        return new LoginResponse

        {

            Success = true,

            Message = "Company registered successfully",

            User = new UserClaimsDto

            {

                UserId = owner.Id,

                Name = owner.Name,

                Email = owner.Email,

                TenantId = owner.TenantId?.ToString(),

                TenantCode = tenant.TenantCode,

                TenantName = tenant.Name,

                TenantCompanyEmail = tenant.CompanyEmail,

                TenantPhone = tenant.Phone,

                TenantTaxId = tenant.TaxId,

                TenantAddress = tenant.Address,

                Role = "TenantAdmin",

                Roles = owner.Roles,

                Permissions = owner.Permissions

            }

        };

    }



    // REGISTER CUSTOMER (Company owner creates customer under their tenant)

    public async Task<LoginResponse> RegisterCustomerAsync(RegisterRequest request, int tenantId)

    {

        PlatformSettingsDto? settings = null;

        if (_platformService != null)

        {

            try { settings = await _platformService.GetPlatformSettingsAsync(); } catch { }

        }



        var errors = new List<string>();

        errors.AddRange(ValidateName(request.Name));

        errors.AddRange(ValidateEmail(request.Email));

        if (request.Password != request.ConfirmPassword)

        {

            errors.Add("Passwords do not match");

        }

        errors.AddRange(ValidatePassword(request.Password, settings));



        if (errors.Any())

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Validation failed",

                Errors = errors

            };

        }



        var existingUser = await _userRepository.GetByEmailAsync(request.Email);

        if (existingUser != null)

        {

            return new LoginResponse

            {

                Success = false,

                Message = "Email already registered"

            };

        }



        var customer = new User

        {

            Name = request.Name.Trim(),

            Username = request.Email.Trim().ToLower(),

            Email = request.Email.Trim().ToLower(),

            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),

            TenantId = tenantId,

            Roles = new List<string> { "Customer" },

            Permissions = new List<string>(DefaultCustomerPortalPermissions),

            IsActive = true,

            CreatedAtUtc = DateTime.UtcNow

        };



        await _userRepository.AddAsync(customer);

        var linkedCustomerId = await EnsureCustomerRecordForUserAsync(customer);
        customer.CustomerId = linkedCustomerId;

        return new LoginResponse

        {

            Success = true,

            Message = "Customer registered successfully",

            User = new UserClaimsDto

            {

                UserId = customer.Id,

                CustomerId = linkedCustomerId,

                Name = customer.Name,

                Email = customer.Email,

                TenantId = customer.TenantId?.ToString(),

                Role = "Customer",

                Roles = customer.Roles,

                Permissions = customer.Permissions

            }

        };

    }

    public async Task<(bool Success, string Message, string? Otp, string? CurrentEmail)> RequestProfileEmailChangeOtpAsync(
        int userId,
        string newEmail,
        string currentPassword)
    {
        if (userId <= 0)
        {
            return (false, "Invalid user account.", null, null);
        }

        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
        {
            return (false, "User account not found.", null, null);
        }

        var emailErrors = ValidateEmail(newEmail);
        if (emailErrors.Any())
        {
            return (false, emailErrors.First(), null, null);
        }

        var normalizedNewEmail = newEmail.Trim().ToLowerInvariant();
        if (string.Equals(user.Email, normalizedNewEmail, StringComparison.OrdinalIgnoreCase))
        {
            return (false, "The new email address matches your current email address.", null, null);
        }

        if (string.IsNullOrWhiteSpace(user.PasswordHash))
        {
            return (false, "Current password verification is unavailable for external sign-in accounts.", null, null);
        }

        if (string.IsNullOrWhiteSpace(currentPassword) || !BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
        {
            return (false, "Incorrect current password.", null, null);
        }

        var existingUser = await _userRepository.GetByEmailAsync(normalizedNewEmail);
        if (existingUser != null && existingUser.Id != userId)
        {
            return (false, "Another user is already registered with this email address.", null, null);
        }

        var prefix = $"{userId}:";
        foreach (var existingKey in _profileEmailChangeOtpStore.Keys)
        {
            if (existingKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                _profileEmailChangeOtpStore.TryRemove(existingKey, out _);
            }
        }

        var otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        _profileEmailChangeOtpStore[$"{userId}:{normalizedNewEmail}"] = new ProfileEmailChangeOtpEntry(
            otp,
            DateTime.UtcNow.AddMinutes(10),
            0);

        return (true, "Verification OTP generated.", otp, user.Email);
    }

    public void ClearProfileEmailChangeOtp(int userId, string newEmail)
    {
        if (userId <= 0 || string.IsNullOrWhiteSpace(newEmail)) return;
        _profileEmailChangeOtpStore.TryRemove($"{userId}:{newEmail.Trim().ToLowerInvariant()}", out _);
    }

    public async Task<(bool Success, string Message)> VerifyCurrentPasswordAsync(int userId, string currentPassword)
    {
        if (userId <= 0)
            return (false, "Invalid user account.");

        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
            return (false, "User account not found.");

        if (string.IsNullOrWhiteSpace(user.PasswordHash))
            return (false, "Current password verification is unavailable for external sign-in accounts.");

        if (string.IsNullOrWhiteSpace(currentPassword) || !BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
            return (false, "Incorrect current password.");

        return (true, "Current password verified.");
    }

    public async Task<(bool Success, string Message, UserClaimsDto? Profile)> ConfirmProfileEmailChangeAsync(
        int userId,
        string newEmail,
        string otp,
        string? name = null,
        string? username = null)
    {
        if (userId <= 0)
        {
            return (false, "Invalid user account.", null);
        }

        var emailErrors = ValidateEmail(newEmail);
        if (emailErrors.Any())
        {
            return (false, emailErrors.First(), null);
        }

        if (string.IsNullOrWhiteSpace(otp))
        {
            return (false, "Verification OTP is required.", null);
        }

        var normalizedNewEmail = newEmail.Trim().ToLowerInvariant();
        var key = $"{userId}:{normalizedNewEmail}";

        if (!_profileEmailChangeOtpStore.TryGetValue(key, out var entry))
        {
            return (false, "No pending OTP verification was found for this email. Please request a new code.", null);
        }

        if (DateTime.UtcNow > entry.Expiry)
        {
            _profileEmailChangeOtpStore.TryRemove(key, out _);
            return (false, "Verification OTP has expired. Please request a new code.", null);
        }

        if (!string.Equals(entry.Otp, otp.Trim(), StringComparison.Ordinal))
        {
            var nextFailures = entry.FailedAttempts + 1;
            if (nextFailures >= 5)
            {
                _profileEmailChangeOtpStore.TryRemove(key, out _);
                return (false, "Too many failed OTP attempts. Please request a new verification code.", null);
            }

            _profileEmailChangeOtpStore[key] = entry with { FailedAttempts = nextFailures };
            return (false, "Invalid verification OTP code.", null);
        }

        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
        {
            return (false, "User account not found.", null);
        }

        var duplicateUser = await _userRepository.GetByEmailAsync(normalizedNewEmail);
        if (duplicateUser != null && duplicateUser.Id != userId)
        {
            return (false, "Another user is already registered with this email address.", null);
        }

        if (!string.IsNullOrWhiteSpace(name))
        {
            var trimmedName = name.Trim();
            if (trimmedName.Length < 2 || trimmedName.Length > 100)
            {
                return (false, "Full Name must be between 2 and 100 characters.", null);
            }
            user.Name = trimmedName;
        }

        _profileEmailChangeOtpStore.TryRemove(key, out _);

        user.Email = normalizedNewEmail;
        if (!string.IsNullOrWhiteSpace(username))
        {
            var normalizedUsername = username.Trim().ToLowerInvariant();
            if (!string.Equals(normalizedUsername, normalizedNewEmail, StringComparison.OrdinalIgnoreCase))
            {
                if (normalizedUsername.Length < 3 || normalizedUsername.Length > 50 ||
                    !Regex.IsMatch(normalizedUsername, @"^[a-zA-Z0-9][a-zA-Z0-9._-]{2,49}$"))
                {
                    return (false, "Username must be 3–50 characters and can only contain letters, numbers, dots, underscores, and hyphens.", null);
                }
            }

            var dupUsername = await _userRepository.GetByUsernameAsync(normalizedUsername);
            if (dupUsername != null && dupUsername.Id != userId)
            {
                return (false, "This username is already taken. Please choose another username.", null);
            }

            var dupEmail = await _userRepository.GetByEmailAsync(normalizedUsername);
            if (dupEmail != null && dupEmail.Id != userId)
            {
                return (false, "This username conflicts with another user's email address.", null);
            }

            user.Username = normalizedUsername;
        }
        else if (string.IsNullOrWhiteSpace(user.Username) ||
                 user.Username.Contains('@', StringComparison.Ordinal))
        {
            user.Username = normalizedNewEmail;
        }
        user.UpdatedAtUtc = DateTime.UtcNow;

        await _userRepository.UpdateAsync(user);

        var profile = new UserClaimsDto
        {
            UserId = user.Id,
            Name = user.Name,
            Email = user.Email,
            TenantId = user.TenantId?.ToString(),
            Role = user.Roles?.FirstOrDefault() ?? "User",
            Roles = user.Roles ?? new List<string>(),
            Permissions = user.Permissions ?? new List<string>()
        };

        return (true, "Profile email updated and verified successfully.", profile);
    }

    private static readonly string[] DefaultCustomerPortalPermissions =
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

    private async Task HydrateCustomerPortalContextAsync(User user)
    {
        var roles = user.Roles ?? new List<string>();
        var isCustomerOnly = roles.Count > 0 && roles.All(r => string.Equals(r, "Customer", StringComparison.OrdinalIgnoreCase));
        if (!isCustomerOnly)
        {
            return;
        }

        var merged = new HashSet<string>(user.Permissions ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
        foreach (var perm in DefaultCustomerPortalPermissions)
        {
            merged.Add(perm);
        }

        if (_roleRepository != null)
        {
            try
            {
                var customerRole = await _roleRepository.GetByNameAsync("Customer");
                if (customerRole?.RolePermissions != null)
                {
                    foreach (var rp in customerRole.RolePermissions)
                    {
                        if (!string.IsNullOrWhiteSpace(rp.Permission?.Code))
                        {
                            merged.Add(rp.Permission.Code);
                        }
                    }
                }
            }
            catch { }
        }

        user.Permissions = merged.ToList();

        if (_customerRepository != null && user.TenantId.HasValue && user.TenantId.Value > 0 && !string.IsNullOrWhiteSpace(user.Email))
        {
            var customer = await _customerRepository.GetByEmailAsync(user.Email.Trim().ToLowerInvariant(), user.TenantId.Value);
            if (customer != null)
            {
                user.CustomerId = customer.Id;
            }
        }
    }

    private async Task<int?> EnsureCustomerRecordForUserAsync(User user)
    {
        if (_customerRepository == null || !user.TenantId.HasValue || user.TenantId.Value <= 0 || string.IsNullOrWhiteSpace(user.Email))
        {
            return null;
        }

        var normalizedEmail = user.Email.Trim().ToLowerInvariant();
        var existing = await _customerRepository.GetByEmailAsync(normalizedEmail, user.TenantId.Value);
        if (existing != null)
        {
            return existing.Id;
        }

        var code = await _customerRepository.GetNextCustomerCodeAsync(user.TenantId.Value);
        var customer = new Customer
        {
            TenantId = user.TenantId.Value,
            CustomerCode = code,
            Name = user.Name,
            Email = normalizedEmail,
            Currency = "INR",
            CustomerType = "Individual",
            Status = "Active",
            CreatedAtUtc = DateTime.UtcNow,
            RowVersion = DateTime.UtcNow
        };
        await _customerRepository.AddAsync(customer);
        return customer.Id;
    }

}
using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using Billing.API.Controllers;
using Billing.API.Middleware;
using Billing.Application;
using Billing.Application.Common;
using Billing.Application.Interfaces;
using Billing.Application.Services;
using Billing.Contracts.Platform;
using Billing.Infrastructure.Data;
using Billing.Infrastructure.Repositories;
using Billing.Infrastructure.Security;
using Billing.Infrastructure.Services;
using Billing.Infrastructure.BackgroundJobs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

// ============================================================
// Controllers
// ============================================================
builder.Services.AddControllers()
    .AddApplicationPart(typeof(AuthController).Assembly)
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.AllowTrailingCommas = true;
        options.JsonSerializerOptions.ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        options.SuppressMapClientErrors = true;
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(e => e.Value?.Errors.Count > 0)
                .SelectMany(e => e.Value!.Errors.Select(x => string.IsNullOrWhiteSpace(x.ErrorMessage) ? "Invalid input value." : x.ErrorMessage))
                .ToList();

            var response = Billing.Contracts.ApiResponse<object>.Fail(
                "One or more validation errors occurred.",
                errors,
                "VALIDATION_ERROR"
            );

            return new BadRequestObjectResult(response);
        };
    });

// ============================================================
// CORS
// ============================================================
builder.WebHost.UseUrls("https://localhost:7117", "http://*:5271");
void SyncAppUrls()
{
    Billing.Application.Common.AppUrlResolver.Configure(
        builder.Configuration["AppUrls:FrontendBaseUrl"],
        builder.Configuration["AppUrls:ApiBaseUrl"]
    );
}
SyncAppUrls();
Microsoft.Extensions.Primitives.ChangeToken.OnChange(
    () => ((IConfiguration)builder.Configuration).GetReloadToken(),
    SyncAppUrls
);

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.SetIsOriginAllowed(_ => true)
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials();
    });
});

// ============================================================
// JWT Configuration
// ============================================================
var jwtSettings = new JwtSettings();

builder.Configuration
    .GetSection(JwtSettings.SectionName)
    .Bind(jwtSettings);

// Legacy configuration fallbacks
var legacyKey = builder.Configuration["Jwt:Key"];

if (!string.IsNullOrWhiteSpace(legacyKey))
{
    jwtSettings.SecretKey = legacyKey;
}

var legacyExpiry = builder.Configuration["Jwt:ExpiryMinutes"];

if (!string.IsNullOrWhiteSpace(legacyExpiry) &&
    int.TryParse(legacyExpiry, out var expMin))
{
    jwtSettings.AccessTokenExpirationMinutes = expMin;
}

var legacyIssuer = builder.Configuration["Jwt:Issuer"];

if (!string.IsNullOrWhiteSpace(legacyIssuer))
{
    jwtSettings.Issuer = legacyIssuer;
}

var legacyAudience = builder.Configuration["Jwt:Audience"];

if (!string.IsNullOrWhiteSpace(legacyAudience))
{
    jwtSettings.Audience = legacyAudience;
}

if (string.IsNullOrWhiteSpace(jwtSettings.SecretKey))
{
    throw new InvalidOperationException(
        "JWT SecretKey is not configured. " +
        "Please add JwtSettings:SecretKey or Jwt:Key to appsettings.json."
    );
}

builder.Services.AddSingleton(jwtSettings);

// ============================================================
// Database
// ============================================================
var connectionString =
    builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection is not configured."
    );

var serverVersion = new MySqlServerVersion(new Version(8, 0, 45));

builder.Services.AddDbContext<BillingDbContext>(options =>
    options.UseMySql(
        connectionString,
        serverVersion,
        mySqlOptions => mySqlOptions.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)
    )
    .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning))
);

// ============================================================
// Application Services
// ============================================================
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, Billing.API.Services.CurrentUserService>();
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<EmailService>();
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddSingleton<ISmtpSecurityValidator, SmtpSecurityValidator>();
builder.Services.AddScoped<ITenantEmailSettingService, TenantEmailSettingService>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<ICustomerInvitationService, CustomerInvitationService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IPurchaseRequestService, PurchaseRequestService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<IDiscountService, DiscountService>();
builder.Services.AddScoped<IDiscountSettingService, DiscountSettingService>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<ITaxSettingService, TaxSettingService>();
builder.Services.AddScoped<ITaxCalculationService, TaxCalculationService>();
builder.Services.AddScoped<IChargeSettingService, ChargeSettingService>();
builder.Services.AddScoped<IChargeCalculationService, ChargeCalculationService>();
builder.Services.AddScoped<INumberingSettingService, NumberingSettingService>();
builder.Services.AddScoped<ICountrySettingService, CountrySettingService>();
builder.Services.AddHttpClient<IExchangeRateProvider, ConfigurableExchangeRateProvider>();
builder.Services.AddScoped<ICurrencyService, CurrencyService>();
builder.Services.AddScoped<IReminderSettingService, ReminderSettingService>();
builder.Services.AddScoped<INumberGenerationService, NumberGenerationService>();
builder.Services.AddScoped<IFinancialCalculationEngine, FinancialCalculationEngine>();
builder.Services.AddScoped<LandingPageService>();
builder.Services.AddScoped<IQuotationService, QuotationService>();
builder.Services.AddScoped<IQuotationActionService, QuotationActionService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IPaymentGatewayService, PaymentGatewayService>();
builder.Services.AddSingleton<Billing.Application.Interfaces.IPaymentLedgerService, Billing.Application.Services.PaymentLedgerService>();
builder.Services.AddScoped<IInvoiceService, InvoiceService>();
builder.Services.AddScoped<IInvoiceTemplateService, InvoiceTemplateService>();
builder.Services.AddSingleton<IInvoicePdfEngine, QuestPdfInvoiceEngine>();
builder.Services.AddSingleton<IQuotationPdfEngine, QuestPdfQuotationEngine>();
builder.Services.AddScoped<IDocumentStorageService, LocalStorageService>();
builder.Services.AddScoped<ICreditNoteService, CreditNoteService>();
builder.Services.AddScoped<ITemplateEngineService, TemplateEngineService>();
builder.Services.AddScoped<INotificationTemplateService, NotificationTemplateService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IInAppNotificationService, InAppNotificationService>();
builder.Services.AddScoped<IUserAdministrationService, UserAdministrationService>();
builder.Services.AddScoped<IRoleAdministrationService, RoleAdministrationService>();
builder.Services.AddScoped<ITenantProvisioningService, TenantProvisioningService>();
builder.Services.AddScoped<IPlatformAdministrationService, PlatformAdministrationService>();

// ============================================================
// Webhook & Integration Services (Module 15)
// ============================================================
AesSecretEncryptionService.ValidateHostConfiguration(builder.Configuration, builder.Environment);
builder.Services.AddSingleton<ISecretEncryptionService, AesSecretEncryptionService>();
builder.Services.AddSingleton(new WebhookSecurityOptions
{
    AllowLocalhostTargets = builder.Configuration.GetValue<bool>("Webhooks:AllowLocalhostTargets", builder.Environment.IsDevelopment())
});
builder.Services.AddSingleton<IWebhookSecurityService, WebhookSecurityService>();
builder.Services.AddHttpClient<IWebhookDispatcher, WebhookDispatcher>();
builder.Services.AddScoped<IOutboxService, OutboxService>();
builder.Services.AddScoped<IWebhookService, WebhookService>();
builder.Services.AddScoped<IWebhookDeliveryService, WebhookDeliveryService>();
builder.Services.AddScoped<IIntegrationApplicationService, IntegrationApplicationService>();

// ============================================================
// Background Worker & Jobs (Module 16)
// ============================================================
builder.Services.AddScoped<IOverdueInvoiceJobService, OverdueInvoiceJobService>();
builder.Services.AddScoped<ISubscriptionTriggerService, SubscriptionTriggerService>();
builder.Services.AddScoped<ISubscriptionService, SubscriptionService>();
builder.Services.AddScoped<ISubscriptionLifecycleJobService, SubscriptionLifecycleJobService>();
builder.Services.AddSingleton(PartialPaymentReminderOptions.Create(
    builder.Configuration.GetValue<double?>("PaymentReminders:PartialPaymentIntervalDays"),
    builder.Configuration.GetValue<double?>("PaymentReminders:PartialPaymentIntervalHours"),
    builder.Configuration.GetValue<double?>("PaymentReminders:PartialPaymentIntervalMinutes")));
builder.Services.AddScoped<IReminderJobService, ReminderJobService>();
builder.Services.AddScoped<IPdfGenerationJobService, PdfGenerationJobService>();
builder.Services.AddScoped<IEmailNotificationJobService, EmailNotificationJobService>();
builder.Services.AddScoped<IWebhookDeliveryJobService, WebhookDeliveryJobService>();
builder.Services.AddScoped<IExportJobService, ExportJobService>();
builder.Services.AddScoped<IOperationalCleanupJobService, OperationalCleanupJobService>();
builder.Services.AddScoped<IBackgroundJobCoordinator, BackgroundJobCoordinator>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ChannelPaymentNotificationQueue>();
builder.Services.AddSingleton<IPaymentNotificationQueue>(sp => sp.GetRequiredService<ChannelPaymentNotificationQueue>());
var runJobsInApiHost = builder.Configuration.GetValue<bool?>("BackgroundJobs:RunInApiHost")
    ?? builder.Configuration.GetValue<bool>("BackgroundWorker:Enabled", true);
if (runJobsInApiHost)
{
    builder.Services.AddHostedService<BackgroundWorkerHostedService>();
    builder.Services.AddHostedService<PaymentNotificationBackgroundService>();
}

// ============================================================
// Repositories
// ============================================================
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IRoleRepository, RoleRepository>();
builder.Services.AddScoped<IUserSessionRepository, UserSessionRepository>();
builder.Services.AddScoped<ITenantRepository, TenantRepository>();
builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
builder.Services.AddScoped<ISubscriptionRepository, SubscriptionRepository>();
builder.Services.AddScoped<IProductRepository, ProductRepository>();
builder.Services.AddScoped<IPurchaseRequestRepository, PurchaseRequestRepository>();
builder.Services.AddScoped<ICustomerInvitationRepository, CustomerInvitationRepository>();
builder.Services.AddScoped<ICategoryRepository, CategoryRepository>();
builder.Services.AddScoped<IDiscountRuleRepository, DiscountRuleRepository>();
builder.Services.AddScoped<IDiscountSettingRepository, DiscountSettingRepository>();
builder.Services.AddScoped<IAuditLogRepository, AuditLogRepository>();
builder.Services.AddScoped<ITaxRepository, TaxRepository>();
builder.Services.AddScoped<IChargeRepository, ChargeRepository>();
builder.Services.AddScoped<INumberingRepository, NumberingRepository>();
builder.Services.AddScoped<ICountrySettingRepository, CountrySettingRepository>();
builder.Services.AddScoped<IExchangeRateRepository, ExchangeRateRepository>();
builder.Services.AddScoped<IReminderSettingRepository, ReminderSettingRepository>();
builder.Services.AddScoped<ITenantEmailSettingRepository, TenantEmailSettingRepository>();
builder.Services.AddScoped<IQuotationRepository, QuotationRepository>();
builder.Services.AddScoped<IInvoiceRepository, InvoiceRepository>();
builder.Services.AddScoped<IInvoiceCommunicationRepository, InvoiceCommunicationRepository>();
builder.Services.AddScoped<IPaymentRepository, PaymentRepository>();
builder.Services.AddScoped<IInvoiceTemplateRepository, InvoiceTemplateRepository>();
builder.Services.AddScoped<ITenantDocumentPreferenceRepository, TenantDocumentPreferenceRepository>();
builder.Services.AddScoped<IInvoiceSnapshotRepository, InvoiceSnapshotRepository>();
builder.Services.AddScoped<IGeneratedDocumentRepository, GeneratedDocumentRepository>();
builder.Services.AddScoped<ICreditNoteRepository, CreditNoteRepository>();
builder.Services.AddScoped<INotificationTemplateRepository, NotificationTemplateRepository>();
builder.Services.AddScoped<INotificationLogRepository, NotificationLogRepository>();
builder.Services.AddScoped<IInAppNotificationRepository, InAppNotificationRepository>();
builder.Services.AddScoped<IWebhookRepository, WebhookRepository>();
builder.Services.AddScoped<IWebhookDeliveryRepository, WebhookDeliveryRepository>();
builder.Services.AddScoped<IIntegrationApplicationRepository, IntegrationApplicationRepository>();
builder.Services.AddScoped<IOutboxRepository, OutboxRepository>();
builder.Services.AddScoped<IExportJobRepository, ExportJobRepository>();
builder.Services.AddScoped<IOperationalCleanupRepository, OperationalCleanupRepository>();
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

// ============================================================
// Authentication / JWT
// ============================================================
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme =
        JwtBearerDefaults.AuthenticationScheme;

    options.DefaultChallengeScheme =
        JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = false;
    options.SaveToken = true;

    options.TokenValidationParameters = new TokenValidationParameters
    {
        // JWT signature
        ValidateIssuerSigningKey = true,

        IssuerSigningKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(jwtSettings.SecretKey)
        ),

        // Issuer
        ValidateIssuer = true,
        ValidIssuer = jwtSettings.Issuer,

        // Audience
        ValidateAudience = true,
        ValidAudience = jwtSettings.Audience,

        // Expiration
        ValidateLifetime = true,

        // No tolerance for expired tokens
        ClockSkew = TimeSpan.Zero
    };

    // ========================================================
    // Session-aware JWT validation
    // ========================================================
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var authHeader = context.Request.Headers.Authorization.ToString();
            if (!string.IsNullOrEmpty(authHeader))
            {
                var token = authHeader.Trim();
                while (token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    token = token.Substring(7).Trim();
                }
                context.Token = token;
            }
            return Task.CompletedTask;
        },
        OnTokenValidated = async context =>
        {
            var userSessionRepo =
                context.HttpContext.RequestServices
                    .GetRequiredService<IUserSessionRepository>();

            var sidClaim =
                context.Principal?.FindFirst("sessionId")?.Value
                ?? context.Principal?.FindFirst(ClaimTypes.Sid)?.Value
                ?? context.Principal?.FindFirst("sid")?.Value;

            // Session ID must exist
            if (string.IsNullOrWhiteSpace(sidClaim))
            {
                context.Fail("Session ID claim is missing.");
                return;
            }

            // Session ID must be a valid integer
            if (!int.TryParse(sidClaim, out var sessionId))
            {
                context.Fail("Session ID claim is invalid.");
                return;
            }

            // Get session from database
            var session =
                await userSessionRepo.GetByIdAsync(sessionId);

            // =================================================
            // Session & inactivity policy (dynamically bound to Platform Settings)
            // =================================================
            PlatformSettingsDto? settings = null;
            try
            {
                var platformService = context.HttpContext.RequestServices.GetService<IPlatformAdministrationService>();
                if (platformService != null)
                {
                    settings = await platformService.GetPlatformSettingsAsync();
                }
            }
            catch { }

            var bgHeader = context.Request.Headers["X-Background-Poll"].ToString();
            var isBackgroundPoll = string.Equals(bgHeader, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(bgHeader, "1", StringComparison.OrdinalIgnoreCase);

            var evaluation = SessionPolicy.EvaluateSession(
                session,
                settings,
                jwtSettings,
                DateTime.UtcNow,
                isBackgroundPoll);

            switch (evaluation.Status)
            {
                case SessionValidationStatus.NotFound:
                case SessionValidationStatus.Revoked:
                case SessionValidationStatus.Expired:
                    context.Fail(evaluation.FailureReason ?? "Session is invalid.");
                    return;

                case SessionValidationStatus.InactivityExpired:
                    await userSessionRepo.RevokeSessionAsync(
                        sessionId,
                        "Session expired due to inactivity"
                    );
                    context.Fail(evaluation.FailureReason ?? "Session has expired due to inactivity.");
                    return;

                case SessionValidationStatus.Valid:
                    // Check inactive or suspended tenant organization
                    var sessionTenant = session?.User?.Tenant;
                    if (sessionTenant != null && (!sessionTenant.IsActive ||
                        string.Equals(sessionTenant.Status, "Inactive", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(sessionTenant.Status, "Suspended", StringComparison.OrdinalIgnoreCase)))
                    {
                        await userSessionRepo.RevokeSessionAsync(sessionId, "Tenant organization is inactive or suspended");
                        context.Fail("Tenant organization is inactive or suspended.");
                        return;
                    }
                    if (evaluation.ShouldUpdateActivity)
                    {
                        await userSessionRepo.UpdateActivityAsync(sessionId, evaluation.SlidingExpiryUtc);
                    }
                    return;
            }
        }
    };
});

// ============================================================
// Authorization
// ============================================================
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("SuperAdminPolicy", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireRole("SuperAdmin");
    });
    options.AddPolicy("SuperAdminOnly", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireRole("SuperAdmin");
    });
});

// ============================================================
// Swagger / OpenAPI
// ============================================================
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "IBMS Billing API",
        Version = "v1",
        Description =
            "Billing Management System API with JWT Authentication " +
            "and Multi-Tenant Isolation"
    });

    // JWT Bearer authentication
    options.AddSecurityDefinition(
        "Bearer",
        new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description =
                "Enter your JWT token. Example: " +
                "Bearer eyJhbGciOiJIUzI1NiIs..."
        }
    );

    options.AddSecurityRequirement(doc =>
        new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecuritySchemeReference(
                    "Bearer",
                    doc
                ),
                new List<string>()
            }
        }
    );

    var apiXmlPath = Path.Combine(AppContext.BaseDirectory, "Billing.API.xml");
    if (File.Exists(apiXmlPath))
    {
        options.IncludeXmlComments(apiXmlPath);
    }

    var contractsXmlPath = Path.Combine(AppContext.BaseDirectory, "Billing.Contracts.xml");
    if (File.Exists(contractsXmlPath))
    {
        options.IncludeXmlComments(contractsXmlPath);
    }
});

// ============================================================
// Build Application
// ============================================================
var app = builder.Build();

// ============================================================
// Database Migration + Seeding
// ============================================================
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;

    var logger =
        services.GetRequiredService<ILogger<Program>>();

    const int maxStartupAttempts = 5;

    for (var attempt = 1; ; attempt++)
    {
        try
        {
            var context =
                services.GetRequiredService<BillingDbContext>();

            logger.LogInformation(
                "Applying pending EF Core database migrations..."
            );

            await context.Database.MigrateAsync();

            logger.LogInformation(
                "Database migrations up to date."
            );

            logger.LogInformation(
                "Executing database initializer & seeding..."
            );

            await DbInitializer.InitializeAsync(services);

            logger.LogInformation(
                "Database seeding completed."
            );

            break;
        }
        catch (Exception ex) when (attempt < maxStartupAttempts && IsTransientDatabaseStartupException(ex))
        {
            var delay = TimeSpan.FromSeconds(attempt * 2);
            logger.LogWarning(
                ex,
                "Database not ready during startup (attempt {Attempt}/{MaxAttempts}). Retrying in {DelaySeconds}s...",
                attempt,
                maxStartupAttempts,
                delay.TotalSeconds
            );
            await Task.Delay(delay);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "An error occurred during database migration or seeding: {Message}",
                ex.Message
            );
            throw;
        }
    }
}

// ============================================================
// Swagger
// ============================================================
// Swagger UI will be available at:
// http://localhost:5000/swagger/index.html
// ============================================================
app.UseSwagger();

app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint(
        "/swagger/v1/swagger.json",
        "IBMS Billing API v1"
    );

    // IMPORTANT:
    // "swagger" gives the standard Swagger URL:
    // /swagger/index.html
    options.RoutePrefix = "swagger";
});

// ============================================================
// Middleware Pipeline
// ============================================================
var forwardedOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.All
};
forwardedOptions.KnownIPNetworks.Clear();
forwardedOptions.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedOptions);

app.Use(async (context, next) =>
{
    string? requestOrigin = null;
    var forwardedHost = context.Request.Headers["X-Forwarded-Host"].FirstOrDefault()?.Split(',')[0].Trim();
    if (!string.IsNullOrWhiteSpace(forwardedHost))
    {
        var forwardedProto = context.Request.Headers["X-Forwarded-Proto"].FirstOrDefault()?.Split(',')[0].Trim();
        var scheme = !string.IsNullOrWhiteSpace(forwardedProto) ? forwardedProto : context.Request.Scheme;
        requestOrigin = $"{scheme}://{forwardedHost}".TrimEnd('/');
    }
    else if (context.Request.Host.HasValue)
    {
        requestOrigin = $"{context.Request.Scheme}://{context.Request.Host.Value}".TrimEnd('/');
    }

    var callerOrigin = Billing.Application.Common.AppUrlResolver.ExtractOrigin(context.Request.Headers.Origin.FirstOrDefault())
        ?? Billing.Application.Common.AppUrlResolver.ExtractOrigin(context.Request.Headers.Referer.FirstOrDefault());

    var nonLoopbackCaller = !Billing.Application.Common.AppUrlResolver.IsLoopbackOrigin(callerOrigin) ? callerOrigin : null;
    var nonLoopbackRequest = !Billing.Application.Common.AppUrlResolver.IsLoopbackOrigin(requestOrigin) ? requestOrigin : null;

    var effectiveFrontend = nonLoopbackCaller ?? nonLoopbackRequest;
    var effectiveApi = nonLoopbackRequest ?? nonLoopbackCaller;

    Billing.Application.Common.AppUrlResolver.RecordObservedPublicUrls(effectiveFrontend, effectiveApi);
    using (Billing.Application.Common.AppUrlResolver.UseRequestUrls(effectiveFrontend, effectiveApi))
    {
        await next();
    }
});

app.UseCors("AllowAll");

// Serve bundled Frontend SPA assets when available so public payment links work over the ngrok/API domain too
var frontendDistPath = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "Frontend", "billing-react", "dist"));
if (!Directory.Exists(frontendDistPath))
{
    frontendDistPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Frontend", "billing-react", "dist"));
}

Microsoft.Extensions.FileProviders.PhysicalFileProvider? frontendFileProvider = null;
if (Directory.Exists(frontendDistPath))
{
    frontendFileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(frontendDistPath);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = frontendFileProvider
    });
}

// Standardized API Error Handling Middleware (IBMSBE-020)
app.UseMiddleware<StandardizedApiErrorMiddleware>();

// Note: UseHttpsRedirection is removed to prevent 307 Temporary Redirect breaking reverse proxy (ngrok) and CORS preflight OPTIONS

app.UseAuthentication();

app.UseAuthorization();

// Platform Maintenance Mode Middleware (BR-06)
app.UseMiddleware<PlatformMaintenanceMiddleware>();

// ============================================================
// Controllers
// ============================================================
app.MapControllers();

// Auto-redirect root URL ("/") to Swagger UI (hidden from Swagger UI documentation)
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

if (frontendFileProvider != null)
{
    var spaIndexPath = Path.Combine(frontendDistPath, "index.html");
    async Task ServeSpaIndexAsync(HttpContext context)
    {
        if (File.Exists(spaIndexPath))
        {
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.SendFileAsync(spaIndexPath);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status404NotFound;
    }

    app.MapGet("/pay/{**slug}", ServeSpaIndexAsync).AllowAnonymous().ExcludeFromDescription();
    app.MapGet("/accept-invitation/{**slug}", ServeSpaIndexAsync).AllowAnonymous().ExcludeFromDescription();
    app.MapGet("/login", ServeSpaIndexAsync).AllowAnonymous().ExcludeFromDescription();
    app.MapGet("/register", ServeSpaIndexAsync).AllowAnonymous().ExcludeFromDescription();
    app.MapGet("/forgot-password", ServeSpaIndexAsync).AllowAnonymous().ExcludeFromDescription();
    app.MapGet("/verify-otp", ServeSpaIndexAsync).AllowAnonymous().ExcludeFromDescription();
    app.MapGet("/reset-password", ServeSpaIndexAsync).AllowAnonymous().ExcludeFromDescription();
    app.MapGet("/portal/{**slug}", ServeSpaIndexAsync).AllowAnonymous().ExcludeFromDescription();
}

// ============================================================
// Run
// ============================================================
app.Run();

public partial class Program
{
    private static bool IsTransientDatabaseStartupException(Exception exception)
    {
        for (var current = exception; current != null; current = current.InnerException)
        {
            if (current is MySqlConnector.MySqlException mySqlEx &&
                (mySqlEx.IsTransient || mySqlEx.ErrorCode == MySqlConnector.MySqlErrorCode.UnableToConnectToHost))
            {
                return true;
            }

            if (current is System.Net.Sockets.SocketException)
            {
                return true;
            }
        }

        return false;
    }
}

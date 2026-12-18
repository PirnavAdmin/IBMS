using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.InvoiceTemplate;
using Billing.Domain.Entities;
using ContractStyle = Billing.Contracts.InvoiceTemplate.TemplateStyle;
using ContractStatus = Billing.Contracts.InvoiceTemplate.TemplateStatus;
using DomainStyle = Billing.Domain.Enums.TemplateStyle;
using DomainStatus = Billing.Domain.Enums.TemplateStatus;

namespace Billing.Application.Services;

public class InvoiceTemplateService : IInvoiceTemplateService
{
    private readonly IInvoiceTemplateRepository _templateRepository;
    private readonly IInvoiceSnapshotRepository _snapshotRepository;
    private readonly IGeneratedDocumentRepository _documentRepository;
    private readonly IInvoiceRepository _invoiceRepository;
    private readonly IInvoicePdfEngine _pdfEngine;
    private readonly IDocumentStorageService _storageService;
    private readonly IAuditLogRepository? _auditLogRepo;
    private readonly ITaxRepository? _taxRepository;
    private readonly IQuotationRepository? _quotationRepository;
    private readonly ITenantRepository? _tenantRepository;
    private readonly ITenantDocumentPreferenceRepository? _preferenceRepository;
    private readonly IQuotationPdfEngine? _quotationPdfEngine;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    public InvoiceTemplateService(
        IInvoiceTemplateRepository templateRepository,
        IInvoiceSnapshotRepository snapshotRepository,
        IGeneratedDocumentRepository documentRepository,
        IInvoiceRepository invoiceRepository,
        IInvoicePdfEngine pdfEngine,
        IDocumentStorageService storageService,
        IAuditLogRepository? auditLogRepo = null,
        ITaxRepository? taxRepository = null,
        IQuotationRepository? quotationRepository = null,
        ITenantRepository? tenantRepository = null,
        ITenantDocumentPreferenceRepository? preferenceRepository = null,
        IQuotationPdfEngine? quotationPdfEngine = null)
    {
        _templateRepository = templateRepository;
        _snapshotRepository = snapshotRepository;
        _documentRepository = documentRepository;
        _invoiceRepository = invoiceRepository;
        _pdfEngine = pdfEngine;
        _storageService = storageService;
        _auditLogRepo = auditLogRepo;
        _taxRepository = taxRepository;
        _quotationRepository = quotationRepository;
        _tenantRepository = tenantRepository;
        _preferenceRepository = preferenceRepository;
        _quotationPdfEngine = quotationPdfEngine;
    }

    public async Task<PagedResult<InvoiceTemplateDto>> GetTemplatesAsync(TemplateFilterRequest filter, int tenantId, CancellationToken ct = default)
    {
        if (tenantId > 0)
        {
            await EnsurePirnavTemplatesAsync(tenantId, ct);
        }

        if (tenantId > 0 && !await _templateRepository.ExistsByNameAsync("Pirnav Gemini Modern", tenantId))
        {
            await EnsurePirnavGeminiModernTemplateAsync(tenantId, ct);
        }

        DomainStyle? domainStyle = null;
        if (!string.IsNullOrWhiteSpace(filter.Style) && !filter.Style.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            if (Enum.TryParse<DomainStyle>(filter.Style, true, out var parsedStyle))
                domainStyle = parsedStyle;
        }

        DomainStatus? domainStatus = null;
        if (!string.IsNullOrWhiteSpace(filter.Status) && !filter.Status.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            if (Enum.TryParse<DomainStatus>(filter.Status, true, out var parsedStatus))
                domainStatus = parsedStatus;
        }

        var (items, totalCount) = await _templateRepository.GetPagedListAsync(
            tenantId,
            filter.Search,
            domainStyle,
            domainStatus,
            filter.PageNumber,
            filter.PageSize);

        var dtos = items.Select(MapToDto).ToList();
        return new PagedResult<InvoiceTemplateDto>(dtos, totalCount, filter.PageNumber, filter.PageSize);
    }

    private async Task EnsurePirnavTemplatesAsync(int tenantId, CancellationToken ct)
    {
        var templatesToEnsure = new (string Name, string Design, string Description, DomainStyle Style)[]
        {
            ("Pirnav Standard Invoice", "Banner", "Reusable Pirnav-branded invoice layout. Customer, invoice, item, payment, and total values are populated from the selected invoice.", DomainStyle.Professional),
            ("Pirnav Template 4", "Corner", "Angled brown corner badge, highlighted balance due box, dashed details strip, and rounded header.", DomainStyle.Professional)
        };

        foreach (var item in templatesToEnsure)
        {
            try
            {
                if (await _templateRepository.ExistsByNameAsync(item.Name, tenantId))
                    continue;

                var template = new InvoiceTemplate
                {
                    TenantId = tenantId,
                    Name = item.Name,
                    Description = item.Description,
                    Style = item.Style,
                    Status = DomainStatus.Active,
                    CurrentVersionNumber = 1,
                    CreatedAtUtc = DateTime.UtcNow,
                    CreatedBy = "SystemSeed"
                };

                var version = new TemplateVersion
                {
                    TenantId = tenantId,
                    VersionNumber = 1,
                    Status = DomainStatus.Active,
                    VersionDescription = $"Initial {item.Name} layout",
                    BrandingJson = "{\"LogoUrl\":\"/template-assets/pirnav.png\",\"LogoName\":\"pirnav.png\",\"LogoPosition\":\"right\",\"LogoWidth\":132,\"PrimaryColor\":\"#6B2D0C\",\"SecondaryColor\":\"#F6EBE3\",\"AccentColor\":\"#D9A57F\",\"FontFamily\":\"Segoe UI\"}",
                    CompanyDetailsJson = "{\"CompanyName\":\"Pirnav Software Solutions Pvt. Ltd.\",\"Email\":\"info@pirnav.com\",\"Phone\":\"+91 8121076485\",\"Website\":\"https://www.pirnav.com/\",\"AddressLine1\":\"Capital Park Road, Madhapur, Hitech City, Hyderabad, Telangana 500081\",\"Country\":\"India\"}",
                    LayoutJson = $"{{\"UsePirnavStandardLayout\":true,\"TemplateDesign\":\"{item.Design}\",\"ShowLogo\":true,\"ShowHeader\":true,\"ShowFooter\":true,\"ShowTaxBreakdown\":true,\"ShowPaymentInstructions\":true,\"ShowTermsAndConditions\":true,\"CurrencyCode\":\"INR\",\"CurrencySymbol\":\"₹\",\"MarginTopMm\":12,\"MarginBottomMm\":12,\"MarginLeftMm\":14,\"MarginRightMm\":14}}",
                    PaymentInstructionsJson = "{}",
                    TermsJson = "{\"TermsAndConditions\":\"1. Payment should be made against this invoice as per the agreed payment terms.\\n2. Please mention the invoice number in all payment references.\\n3. Any billing discrepancy should be reported within 7 days from the invoice date.\\n4. Services are subject to the agreed scope and commercial terms.\",\"FooterNote\":\"Thank you for choosing us! This is a system-generated invoice and does not require a physical signature.\"}",
                    CreatedAtUtc = DateTime.UtcNow,
                    CreatedBy = "SystemSeed"
                };

                template.Versions.Add(version);
                await _templateRepository.AddAsync(template);
                template.ActiveVersionId = version.Id;
                await _templateRepository.UpdateAsync(template);
            }
            catch
            {
                // Ignore concurrent creation
            }
        }
    }

    private async Task EnsurePirnavGeminiModernTemplateAsync(int tenantId, CancellationToken ct)
    {
        try
        {
            var geminiTemplate = new InvoiceTemplate
            {
                TenantId = tenantId,
                Name = "Pirnav Gemini Modern",
                Description = "Modern two-column sidebar layout created with Gemini AI featuring branded company credentials, recipient billing, itemized billing with duration, and executive balance summary.",
                Style = DomainStyle.Professional,
                Status = DomainStatus.Active,
                CurrentVersionNumber = 1,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = "SystemSeed"
            };

            var geminiVersion = new TemplateVersion
            {
                TenantId = tenantId,
                VersionNumber = 1,
                Status = DomainStatus.Active,
                VersionDescription = "Initial Gemini AI modern sidebar invoice layout",
                BrandingJson = "{\"LogoUrl\":\"/template-assets/pirnav.png\",\"LogoName\":\"pirnav.png\",\"LogoPosition\":\"left\",\"LogoWidth\":140,\"PrimaryColor\":\"#5A2D16\",\"SecondaryColor\":\"#C98A5E\",\"AccentColor\":\"#F6EFEA\",\"FontFamily\":\"Segoe UI\"}",
                CompanyDetailsJson = "{\"CompanyName\":\"Pirnav Software Solutions Pvt. Ltd.\",\"Email\":\"pradeep@pirnav.com\",\"Phone\":\"+91 8121076485\",\"Website\":\"https://www.pirnav.com/\",\"AddressLine1\":\"Capital Park Road, Cyber Hills Colony, VIP Hills\",\"City\":\"Madhapur, Hitech City, Hyderabad\",\"State\":\"Telangana\",\"PostalCode\":\"500081\",\"Country\":\"India\"}",
                LayoutJson = "{\"UsePirnavSidebarLayout\":true,\"UsePirnavStandardLayout\":false,\"ShowLogo\":true,\"ShowHeader\":true,\"ShowFooter\":true,\"ShowTaxBreakdown\":true,\"ShowPaymentInstructions\":true,\"ShowTermsAndConditions\":true,\"CurrencyCode\":\"INR\",\"CurrencySymbol\":\"₹\",\"MarginTopMm\":0,\"MarginBottomMm\":8,\"MarginLeftMm\":0,\"MarginRightMm\":10}",
                PaymentInstructionsJson = "{}",
                TermsJson = "{\"TermsAndConditions\":\"1. Payment should be made against this invoice as per the agreed payment terms.\\n2. Please mention the invoice number in all payment references.\\n3. Any billing discrepancy should be reported within 7 days from the invoice date.\\n4. Services are subject to the agreed scope and commercial terms.\",\"FooterNote\":\"Thank you for choosing us!\\nThis is a system-generated invoice and does not require a physical signature.\"}",
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = "SystemSeed"
            };

            geminiTemplate.Versions.Add(geminiVersion);
            await _templateRepository.AddAsync(geminiTemplate);
            geminiTemplate.ActiveVersionId = geminiVersion.Id;
            await _templateRepository.UpdateAsync(geminiTemplate);
        }
        catch
        {
            // Ignore concurrent creation
        }
    }

    public async Task<InvoiceTemplateDto> GetTemplateByIdAsync(int id, int tenantId, CancellationToken ct = default)
    {
        var template = await _templateRepository.GetByIdAsync(id, tenantId, includeVersions: true);
        if (template == null)
            throw new KeyNotFoundException($"Invoice template with ID {id} not found.");

        return MapToDto(template);
    }

    private static readonly Regex ValidTemplateNameRegex = new(@"^[A-Za-z0-9\s\-_.()&]+$", RegexOptions.Compiled);
    private static readonly Regex ValidCompanyNameRegex = new(@"^[\p{L}\p{M}0-9\s\-'.,()&]+$", RegexOptions.Compiled);
    private static readonly Regex ValidCompanyAddressRegex = new(@"^[\p{L}\p{M}0-9\s,.\-/&'():]+$", RegexOptions.Compiled);
    private static readonly Regex ValidCompanyEmailRegex = new(@"^[a-zA-Z0-9]+([._+-][a-zA-Z0-9]+)*@[a-zA-Z0-9]+([.-][a-zA-Z0-9]+)*\.[a-zA-Z]{2,}$", RegexOptions.Compiled);
    private static readonly Regex ValidGstinRegex = new(@"^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z]{1}[1-9A-Z]{1}Z[0-9A-Z]{1}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static void ValidateCompanyName(string? companyName)
    {
        var trimmed = (companyName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return;
        if (trimmed.Length > 150)
            throw new InvalidOperationException("Company Name cannot exceed 150 characters.");
        if (!ValidCompanyNameRegex.IsMatch(trimmed))
            throw new InvalidOperationException("Company Name can only contain letters, numbers, spaces, hyphens, apostrophes, periods, commas, parentheses, and ampersands.");
    }

    private static void ValidateCompanyAddress(string? address)
    {
        var trimmed = (address ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return;
        if (trimmed.Length > 500)
            throw new InvalidOperationException("Address cannot exceed 500 characters.");
        if (!ValidCompanyAddressRegex.IsMatch(trimmed))
            throw new InvalidOperationException("Address can only contain letters, numbers, spaces, commas, periods, hyphens, slashes, and & ' ( ) :.");
    }

    private static void ValidateCompanyEmail(string? email)
    {
        var trimmed = (email ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return;
        if (!ValidCompanyEmailRegex.IsMatch(trimmed))
            throw new InvalidOperationException("Special characters are not allowed in the email address format.");
    }

    private static string ValidateTemplateName(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            throw new InvalidOperationException("Template name is required.");
        if (trimmed.Length < 2)
            throw new InvalidOperationException("Template name must contain at least 2 characters.");
        if (trimmed.Length > 128)
            throw new InvalidOperationException("Template name cannot exceed 128 characters.");
        if (!ValidTemplateNameRegex.IsMatch(trimmed))
            throw new InvalidOperationException("Template name can only contain letters, numbers, spaces, and - _ . ( ) &.");
        return trimmed;
    }

    public async Task<InvoiceTemplateDto> CreateTemplateAsync(CreateTemplateRequest request, int tenantId, string user, CancellationToken ct = default)
    {
        var validName = ValidateTemplateName(request.Name);
        ValidateInvoiceHeader(request.Terms);
        ValidatePhoneNumber(request.CompanyDetails);
        ValidateAndNormalizeGstin(request.CompanyDetails);
        ValidateAccountHolderName(request.PaymentInstructions);
        ValidateBankName(request.PaymentInstructions);
        ValidateIfscCode(request.PaymentInstructions);
        ValidateBranchName(request.PaymentInstructions);
        ValidateNetBankingBanks(request.PaymentInstructions);
        if (await _templateRepository.ExistsByNameAsync(request.Name, tenantId))
            throw new InvalidOperationException($"An invoice template with the name '{request.Name}' already exists.");

        var template = new InvoiceTemplate
        {
            TenantId = tenantId,
            Name = validName,
            Description = request.Description,
            Style = (DomainStyle)request.Style,
            Status = request.SetAsDefault ? DomainStatus.Active : DomainStatus.Draft,
            IsDefault = request.SetAsDefault,
            CurrentVersionNumber = 1,
            CreatedBy = user,
            CreatedAtUtc = DateTime.UtcNow
        };

        var initialVersion = new TemplateVersion
        {
            TenantId = tenantId,
            VersionNumber = 1,
            Status = request.SetAsDefault ? DomainStatus.Active : DomainStatus.Draft,
            VersionDescription = "Initial template version",
            BrandingJson = JsonSerializer.Serialize(request.Branding, JsonOpts),
            CompanyDetailsJson = JsonSerializer.Serialize(request.CompanyDetails, JsonOpts),
            LayoutJson = JsonSerializer.Serialize(request.Layout, JsonOpts),
            PaymentInstructionsJson = JsonSerializer.Serialize(request.PaymentInstructions, JsonOpts),
            TermsJson = JsonSerializer.Serialize(request.Terms, JsonOpts),
            CreatedBy = user,
            CreatedAtUtc = DateTime.UtcNow
        };

        template.Versions.Add(initialVersion);
        await _templateRepository.AddAsync(template);

        // Link active version id if default
        if (request.SetAsDefault)
        {
            template.ActiveVersionId = initialVersion.Id;
            await _templateRepository.UpdateAsync(template);
        }

        await RecordAuditAsync(tenantId, "Template Created", "InvoiceTemplate", template.Id.ToString(), user, $"Created template '{template.Name}' with initial version v1", ct);

        return MapToDto(template);
    }

    public Task<InvoiceTemplateDto> UpdateTemplateAsync(int id, UpdateTemplateRequest request, int tenantId, string user, CancellationToken ct = default)
        => UpdateTemplateCoreAsync(id, request, tenantId, user, allowProtectedCompanySync: false, ct);

    private async Task<InvoiceTemplateDto> UpdateTemplateCoreAsync(
        int id,
        UpdateTemplateRequest request,
        int tenantId,
        string user,
        bool allowProtectedCompanySync,
        CancellationToken ct = default,
        bool validateCompanyDetails = true,
        bool validatePaymentInstructions = true,
        bool validateTerms = true)
    {
        var validName = allowProtectedCompanySync
            ? (request.Name ?? string.Empty).Trim()
            : ValidateTemplateName(request.Name);
        if (validateTerms)
        {
            ValidateInvoiceHeader(request.Terms);
        }
        if (validateCompanyDetails)
        {
            ValidateCompanyName(request.CompanyDetails?.CompanyName);
            ValidatePhoneNumber(request.CompanyDetails);
            ValidateAndNormalizeGstin(request.CompanyDetails);
        }
        if (validatePaymentInstructions)
        {
            ValidateAccountHolderName(request.PaymentInstructions);
            ValidateBankName(request.PaymentInstructions);
            ValidateIfscCode(request.PaymentInstructions);
            ValidateBranchName(request.PaymentInstructions);
            ValidateNetBankingBanks(request.PaymentInstructions);
        }
        var template = await _templateRepository.GetByIdAsync(id, tenantId, includeVersions: true);
        if (template == null)
            throw new KeyNotFoundException($"Invoice template with ID {id} not found.");

        // Direct editing of the default template is allowed; only validate unique name.

        if (await _templateRepository.ExistsByNameAsync(request.Name, tenantId, excludeId: id))
            throw new InvalidOperationException($"An invoice template with the name '{request.Name}' already exists.");

        template.Name = validName;
        template.Description = request.Description;
        template.Style = (DomainStyle)request.Style;
        template.UpdatedAtUtc = DateTime.UtcNow;
        template.UpdatedBy = user;

        var activeVersion = ResolveActiveVersion(template)
            ?? template.Versions.Where(v => v.Status == DomainStatus.Draft).OrderByDescending(v => v.VersionNumber).FirstOrDefault();

        if (activeVersion != null)
        {
            var prevBranding = DeserializeConfig<BrandingConfigDto>(activeVersion.BrandingJson);
            request.Branding ??= new BrandingConfigDto();
            if (request.Branding.SidebarLogoUrl == null)
            {
                request.Branding.SidebarLogoUrl = prevBranding.SidebarLogoUrl;
                request.Branding.SidebarLogoName ??= prevBranding.SidebarLogoName;
            }
            if (request.Branding.PortalLogoUrl == null)
            {
                request.Branding.PortalLogoUrl = prevBranding.PortalLogoUrl;
                request.Branding.PortalLogoName ??= prevBranding.PortalLogoName;
            }
            if (request.Branding.AppBrandName == null)
            {
                request.Branding.AppBrandName = prevBranding.AppBrandName;
            }
            if (request.Branding.AppBrandSubtitle == null)
            {
                request.Branding.AppBrandSubtitle = prevBranding.AppBrandSubtitle;
            }
        }

        if (activeVersion != null && activeVersion.Status == DomainStatus.Active)
        {
            // Create a new draft version to preserve active version immutability
            var nextVersionNumber = template.Versions.Max(v => v.VersionNumber) + 1;
            var newVersion = new TemplateVersion
            {
                TenantId = tenantId,
                TemplateId = template.Id,
                VersionNumber = nextVersionNumber,
                Status = DomainStatus.Draft,
                VersionDescription = $"Draft revision {nextVersionNumber}",
                BrandingJson = JsonSerializer.Serialize(request.Branding, JsonOpts),
                CompanyDetailsJson = JsonSerializer.Serialize(request.CompanyDetails, JsonOpts),
                LayoutJson = JsonSerializer.Serialize(request.Layout, JsonOpts),
                PaymentInstructionsJson = JsonSerializer.Serialize(request.PaymentInstructions, JsonOpts),
                TermsJson = JsonSerializer.Serialize(request.Terms, JsonOpts),
                CreatedBy = user,
                CreatedAtUtc = DateTime.UtcNow
            };

            template.CurrentVersionNumber = activeVersion.VersionNumber;
            template.ActiveVersionId = activeVersion.Id;
            template.Versions.Add(newVersion);
            await _templateRepository.AddVersionAsync(newVersion);
        }
        else if (activeVersion != null)
        {
            // Update the existing draft version in-place
            activeVersion.BrandingJson = JsonSerializer.Serialize(request.Branding, JsonOpts);
            activeVersion.CompanyDetailsJson = JsonSerializer.Serialize(request.CompanyDetails, JsonOpts);
            activeVersion.LayoutJson = JsonSerializer.Serialize(request.Layout, JsonOpts);
            activeVersion.PaymentInstructionsJson = JsonSerializer.Serialize(request.PaymentInstructions, JsonOpts);
            activeVersion.TermsJson = JsonSerializer.Serialize(request.Terms, JsonOpts);
            await _templateRepository.UpdateVersionAsync(activeVersion);
        }

        await _templateRepository.UpdateAsync(template);

        await RecordAuditAsync(tenantId, "Template Updated", "InvoiceTemplate", template.Id.ToString(), user, request.ChangeDescription ?? $"Updated template '{template.Name}' (version v{template.Versions.Max(v => v.VersionNumber)})", ct);

        return MapToDto(template);
    }

    private static void ValidateIfscCode(PaymentInstructionsConfigDto? paymentInstructions)
    {
        var ifscCode = paymentInstructions?.IfscCode?.Trim();
        if (!string.IsNullOrEmpty(ifscCode)
            && !Regex.IsMatch(ifscCode, "^[A-Z]{4}0[A-Z0-9]{6}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            throw new InvalidOperationException("Enter a valid IFSC code, for example SBIN0001234.");
        }
    }

    private static void ValidateInvoiceHeader(TermsConfigDto? terms)
    {
        var header = terms?.HeaderText;
        if (header != null
            && (header.Length > 120 || !Regex.IsMatch(header, @"^[\p{L}\p{N}\s.,!?""'():;&+#/-]{0,120}$", RegexOptions.CultureInvariant)))
        {
            throw new InvalidOperationException("Header text must be 120 characters or fewer and use letters, numbers, spaces, and common punctuation only.");
        }
    }

    private static void ValidatePhoneNumber(CompanyDetailsConfigDto? companyDetails)
    {
        var phone = companyDetails?.Phone?.Trim();
        if (string.IsNullOrEmpty(phone)) return;

        var normalized = Regex.Replace(phone, @"[\s()-]+", string.Empty, RegexOptions.CultureInvariant);
        if (!Regex.IsMatch(phone, @"^[0-9()\s+-]+$", RegexOptions.CultureInvariant)
            || !Regex.IsMatch(normalized, @"^(?:\+91)?[6-9][0-9]{9}$", RegexOptions.CultureInvariant))
        {
            throw new InvalidOperationException("Enter a valid 10-digit Indian mobile number without spaces, optionally prefixed with +91.");
        }
    }

    private static string? ValidateAndNormalizeGstin(CompanyDetailsConfigDto? companyDetails)
    {
        if (companyDetails == null) return null;

        var raw = companyDetails.TaxId?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            companyDetails.TaxId = null;
            return null;
        }

        var normalized = raw.ToUpperInvariant();
        if (!ValidGstinRegex.IsMatch(normalized))
        {
            throw new InvalidOperationException("Enter a valid 15-character GSTIN (e.g., 27AAPFU0939F1ZV).");
        }

        companyDetails.TaxId = normalized;
        return normalized;
    }

    private async Task ApplyTenantCompanyDetailsAsync(TemplateVersionDto versionDto, int tenantId)
    {
        if (_tenantRepository == null || tenantId <= 0) return;

        try
        {
            var tenant = await _tenantRepository.GetByIdAsync(tenantId);
            if (tenant == null) return;

            versionDto.CompanyDetails ??= new CompanyDetailsConfigDto();
            if (!string.IsNullOrWhiteSpace(tenant.Name))
            {
                versionDto.CompanyDetails.CompanyName = tenant.Name.Trim();
            }
            versionDto.CompanyDetails.TaxId = string.IsNullOrWhiteSpace(tenant.TaxId)
                ? null
                : tenant.TaxId.Trim().ToUpperInvariant();
        }
        catch
        {
            // Non-blocking tenant lookup
        }
    }

    private static void ValidateAccountHolderName(PaymentInstructionsConfigDto? paymentInstructions)
    {
        var accountHolderName = paymentInstructions?.AccountHolderName?.Trim();
        if (!string.IsNullOrEmpty(accountHolderName)
            && !Regex.IsMatch(accountHolderName, @"^(?=.*\p{L})[\p{L}\p{M} .’'&-]{2,100}$", RegexOptions.CultureInvariant))
        {
            throw new InvalidOperationException("Account holder name can contain letters, spaces, apostrophes, hyphens, periods, and ampersands only.");
        }
    }

    private static void ValidateBankName(PaymentInstructionsConfigDto? paymentInstructions)
    {
        var bankName = paymentInstructions?.BankName?.Trim();
        if (!string.IsNullOrEmpty(bankName)
            && !Regex.IsMatch(bankName, @"^(?=.*\p{L})[\p{L}\p{M} .&'-]{2,100}$", RegexOptions.CultureInvariant))
        {
            throw new InvalidOperationException("Bank name can contain letters, spaces, periods, hyphens, and ampersands only.");
        }
    }

    private static void ValidateBranchName(PaymentInstructionsConfigDto? paymentInstructions)
    {
        var branch = paymentInstructions?.Branch?.Trim();
        if (!string.IsNullOrEmpty(branch)
            && !Regex.IsMatch(branch, @"^(?=.*\p{L})[\p{L}\p{N} .,'&()/\-]{2,100}$", RegexOptions.CultureInvariant))
        {
            throw new InvalidOperationException("Enter a valid branch name using letters, numbers, spaces, and common punctuation.");
        }
    }

    private static void ValidateNetBankingBanks(PaymentInstructionsConfigDto? paymentInstructions)
    {
        var banks = paymentInstructions?.NetBankingBanks?.Trim();
        if (string.IsNullOrEmpty(banks) || string.Equals(banks, "All Indian Banks", StringComparison.OrdinalIgnoreCase)) return;
        if (banks.Length > 4000)
        {
            throw new InvalidOperationException("NetBanking bank names must be 4,000 characters or fewer.");
        }

        var names = banks.Split(',', StringSplitOptions.TrimEntries);
        if (names.Any(name => string.IsNullOrWhiteSpace(name)
            || !Regex.IsMatch(name, @"^(?=.*\p{L})[\p{L}\p{N} .&()/-]{2,100}$", RegexOptions.CultureInvariant)))
        {
            throw new InvalidOperationException("Enter valid bank names separated by commas. Bank names must contain letters and use supported punctuation only.");
        }
    }

    public async Task<InvoiceTemplateDto> DuplicateTemplateAsync(int id, DuplicateTemplateRequest request, int tenantId, string user, CancellationToken ct = default)
    {
        var source = await _templateRepository.GetByIdAsync(id, tenantId, includeVersions: true);
        if (source == null)
            throw new KeyNotFoundException($"Invoice template with ID {id} not found.");

        if (await _templateRepository.ExistsByNameAsync(request.NewTemplateName, tenantId))
            throw new InvalidOperationException($"An invoice template with the name '{request.NewTemplateName}' already exists.");

        var sourceVersion = ResolveActiveVersion(source)
            ?? source.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();

        var duplicate = new InvoiceTemplate
        {
            TenantId = tenantId,
            Name = request.NewTemplateName.Trim(),
            Description = request.NewDescription ?? $"Duplicated from {source.Name}",
            Style = source.Style,
            Status = DomainStatus.Draft,
            IsDefault = false,
            CurrentVersionNumber = 1,
            CreatedBy = user,
            CreatedAtUtc = DateTime.UtcNow
        };

        var clonedLayoutJson = sourceVersion?.LayoutJson ?? "{}";
        if (IsProtectedDefaultTemplate(source))
        {
            var layoutDto = DeserializeConfig<LayoutConfigDto>(clonedLayoutJson);
            layoutDto.UsePirnavStandardLayout = false;
            layoutDto.UsePirnavSidebarLayout = false;
            if (string.IsNullOrWhiteSpace(layoutDto.TemplateDesign)
                || (!layoutDto.TemplateDesign.StartsWith("Gallery", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(layoutDto.TemplateDesign, "WaveClean", StringComparison.OrdinalIgnoreCase)))
            {
                layoutDto.TemplateDesign = "GalleryStandard";
            }
            clonedLayoutJson = JsonSerializer.Serialize(layoutDto, JsonOpts);
        }

        var initialVersion = new TemplateVersion
        {
            TenantId = tenantId,
            VersionNumber = 1,
            Status = DomainStatus.Draft,
            VersionDescription = $"Initial version cloned from {source.Name} v{sourceVersion?.VersionNumber ?? 1}",
            BrandingJson = sourceVersion?.BrandingJson ?? "{}",
            CompanyDetailsJson = sourceVersion?.CompanyDetailsJson ?? "{}",
            LayoutJson = clonedLayoutJson,
            PaymentInstructionsJson = sourceVersion?.PaymentInstructionsJson ?? "{}",
            TermsJson = sourceVersion?.TermsJson ?? "{}",
            CreatedBy = user,
            CreatedAtUtc = DateTime.UtcNow
        };

        duplicate.Versions.Add(initialVersion);
        await _templateRepository.AddAsync(duplicate);

        await RecordAuditAsync(tenantId, "Template Duplicated", "InvoiceTemplate", duplicate.Id.ToString(), user, $"Cloned from template #{id} into '{duplicate.Name}'", ct);

        return MapToDto(duplicate);
    }

    public async Task<InvoiceTemplateDto> ActivateTemplateAsync(int id, int? versionNumber, int tenantId, string user, CancellationToken ct = default)
    {
        var template = await _templateRepository.GetByIdAsync(id, tenantId, includeVersions: true);
        if (template == null)
            throw new KeyNotFoundException($"Invoice template with ID {id} not found.");

        TemplateVersion? targetVersion = null;
        if (versionNumber.HasValue)
        {
            targetVersion = template.Versions.FirstOrDefault(v => v.VersionNumber == versionNumber.Value);
            if (targetVersion == null)
                throw new KeyNotFoundException($"Version {versionNumber.Value} was not found on template {id}.");
        }
        else
        {
            targetVersion = template.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
        }

        if (targetVersion != null)
        {
            targetVersion.Status = DomainStatus.Active;
            await _templateRepository.UpdateVersionAsync(targetVersion);
            template.ActiveVersionId = targetVersion.Id;
            template.CurrentVersionNumber = targetVersion.VersionNumber;
        }

        template.Status = DomainStatus.Active;
        template.UpdatedAtUtc = DateTime.UtcNow;
        template.UpdatedBy = user;

        await _templateRepository.UpdateAsync(template);

        await RecordAuditAsync(tenantId, "Version Activated", "InvoiceTemplate", template.Id.ToString(), user, $"Activated version v{(targetVersion?.VersionNumber ?? template.CurrentVersionNumber)} for '{template.Name}'", ct);

        return MapToDto(template);
    }

    public async Task<InvoiceTemplateDto> SetDefaultTemplateAsync(int id, int tenantId, string user, CancellationToken ct = default)
    {
        var template = await _templateRepository.GetByIdAsync(id, tenantId, includeVersions: true);
        if (template == null)
            throw new KeyNotFoundException($"Invoice template with ID {id} not found.");

        var version = ResolveActiveVersion(template)
            ?? template.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
        if (version == null)
            throw new InvalidOperationException("A template version is required before it can be set as default.");

        await _templateRepository.ClearDefaultTemplateAsync(tenantId, template.Id, ct);

        if (version.Status != DomainStatus.Active)
        {
            version.Status = DomainStatus.Active;
            await _templateRepository.UpdateVersionAsync(version);
        }

        template.IsDefault = true;
        template.Status = DomainStatus.Active;
        template.ActiveVersionId = version.Id;
        template.CurrentVersionNumber = version.VersionNumber;
        template.UpdatedAtUtc = DateTime.UtcNow;
        template.UpdatedBy = user;
        await _templateRepository.UpdateAsync(template);

        if (_preferenceRepository != null)
        {
            var existingPref = await _preferenceRepository.GetByTenantIdAsync(tenantId, ct);
            await _preferenceRepository.UpsertAsync(new TenantDocumentPreference
            {
                TenantId = tenantId,
                InvoiceTemplateId = template.Id,
                InvoiceUseProtectedDefault = IsProtectedDefaultTemplate(template),
                QuotationTemplateId = existingPref?.QuotationTemplateId,
                UpdatedAtUtc = DateTime.UtcNow,
                UpdatedBy = user
            }, ct);
        }

        await RecordAuditAsync(tenantId, "Template Set as Default", "InvoiceTemplate", template.Id.ToString(), user, $"Set '{template.Name}' version v{version.VersionNumber} as the default invoice PDF template.", ct);

        return MapToDto(template);
    }

    public async Task<InvoiceTemplateDto> DeactivateTemplateAsync(int id, int tenantId, string user, CancellationToken ct = default)
    {
        var template = await _templateRepository.GetByIdAsync(id, tenantId, includeVersions: true);
        if (template == null)
            throw new KeyNotFoundException($"Invoice template with ID {id} not found.");

        if (template.IsDefault)
            throw new InvalidOperationException("Default invoice template cannot be deactivated. Please set another template as default first.");

        template.Status = DomainStatus.Inactive;
        template.IsDefault = false;
        template.UpdatedAtUtc = DateTime.UtcNow;
        template.UpdatedBy = user;

        await _templateRepository.UpdateAsync(template);

        await ClearSelectionsReferencingTemplateAsync(tenantId, id, user, ct);

        await RecordAuditAsync(tenantId, "Template Deactivated", "InvoiceTemplate", template.Id.ToString(), user, $"Deactivated template '{template.Name}'", ct);

        return MapToDto(template);
    }

    public async Task<List<TemplateVersionDto>> GetTemplateVersionsAsync(int templateId, int tenantId, CancellationToken ct = default)
    {
        var template = await _templateRepository.GetByIdAsync(templateId, tenantId, includeVersions: true);
        if (template == null)
            throw new KeyNotFoundException($"Invoice template with ID {templateId} not found.");

        var activeVersion = ResolveActiveVersion(template);
        return template.Versions
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => MapVersionToDto(v, v == activeVersion))
            .ToList();
    }

    public async Task<bool> DeleteTemplateAsync(int id, int tenantId, string user, CancellationToken ct = default)
    {
        var template = await _templateRepository.GetByIdAsync(id, tenantId, includeVersions: true);
        if (template == null)
            throw new KeyNotFoundException($"Invoice template with ID {id} not found.");

        if (template.IsDefault || IsProtectedDefaultTemplate(template))
            throw new InvalidOperationException("Default system invoice template cannot be deleted. Please set another template as default first.");

        template.Status = DomainStatus.Archived;
        template.UpdatedAtUtc = DateTime.UtcNow;
        template.UpdatedBy = user;

        await _templateRepository.UpdateAsync(template);

        await ClearSelectionsReferencingTemplateAsync(tenantId, id, user, ct);

        await RecordAuditAsync(tenantId, "Template Archived", "InvoiceTemplate", id.ToString(), user, $"Archived template '{template.Name}'", ct);

        return true;
    }

    private async Task ClearSelectionsReferencingTemplateAsync(int tenantId, int templateId, string user, CancellationToken ct)
    {
        if (_preferenceRepository == null) return;
        var pref = await _preferenceRepository.GetByTenantIdAsync(tenantId, ct);
        if (pref == null) return;

        var changed = false;
        if (pref.InvoiceTemplateId == templateId)
        {
            var protectedDefault = await ResolveProtectedDefaultTemplateAsync(tenantId);
            pref.InvoiceTemplateId = protectedDefault?.Id;
            pref.InvoiceUseProtectedDefault = true;
            if (protectedDefault != null && !protectedDefault.IsDefault)
            {
                protectedDefault.IsDefault = true;
                await _templateRepository.UpdateAsync(protectedDefault);
            }
            changed = true;
        }
        if (pref.QuotationTemplateId == templateId)
        {
            pref.QuotationTemplateId = null;
            changed = true;
        }
        if (changed)
        {
            pref.UpdatedAtUtc = DateTime.UtcNow;
            pref.UpdatedBy = user;
            await _preferenceRepository.UpsertAsync(pref, ct);
        }
    }

    public async Task<byte[]> GeneratePreviewPdfAsync(TemplatePreviewRequest request, int tenantId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.QuotationId.HasValue && request.QuotationId.Value > 0 && _quotationRepository != null)
        {
            var quotation = await _quotationRepository.GetByIdAsync(request.QuotationId.Value, tenantId);
            if (quotation == null)
                throw new KeyNotFoundException($"Quotation with ID {request.QuotationId.Value} not found.");

            request.DocumentType = "Quotation";
            request.CustomSampleData = BuildQuotationSnapshotDto(quotation, request.Layout);
        }

        var pdfBytes = _pdfEngine.GeneratePreviewPdf(request);
        return pdfBytes;
    }

    public async Task<InvoicePdfResponse> GenerateInvoicePdfAsync(GenerateInvoicePdfRequest request, int tenantId, string user, CancellationToken ct = default)
    {
        var invoice = await _invoiceRepository.GetByIdAsync(request.InvoiceId, tenantId);
        if (invoice == null)
            throw new KeyNotFoundException($"Invoice with ID {request.InvoiceId} not found.");

        // Check if an existing physical document exists and regeneration is not forced
        var existingDoc = await _documentRepository.GetByInvoiceIdAsync(request.InvoiceId, tenantId);
        if (existingDoc != null && !request.ForceRegenerate)
        {
            var existsOnDisk = await _storageService.ExistsAsync(existingDoc.StoragePath, tenantId, ct);
            if (existsOnDisk)
            {
                return new InvoicePdfResponse
                {
                    InvoiceId = invoice.Id,
                    InvoiceNumber = invoice.InvoiceNumber,
                    DocumentId = existingDoc.Id,
                    FileName = existingDoc.FileName,
                    DownloadUrl = $"/api/v1/invoices/{invoice.Id}/pdf",
                    FileSizeBytes = existingDoc.FileSizeBytes,
                    GeneratedAtUtc = existingDoc.CreatedAtUtc,
                    IsHistoricalReproduction = true
                };
            }
        }

        // Determine template & version to use
        InvoiceTemplate? template = null;
        if (request.OverrideTemplateId.HasValue)
        {
            template = await _templateRepository.GetByIdAsync(request.OverrideTemplateId.Value, tenantId, includeVersions: true);
        }

        if (template == null && _preferenceRepository != null)
        {
            var pref = await _preferenceRepository.GetByTenantIdAsync(tenantId, ct);
            if (pref != null && !pref.InvoiceUseProtectedDefault && pref.InvoiceTemplateId.HasValue)
            {
                var selected = await _templateRepository.GetByIdAsync(pref.InvoiceTemplateId.Value, tenantId, includeVersions: true);
                if (selected != null && selected.Status != DomainStatus.Archived)
                    template = selected;
            }
            else if (pref?.InvoiceUseProtectedDefault == true)
            {
                template = await ResolveProtectedDefaultTemplateAsync(tenantId);
            }
        }

        template ??= await _templateRepository.GetDefaultTemplateAsync(tenantId)
                     ?? await ResolveProtectedDefaultTemplateAsync(tenantId)
                     ?? (await _templateRepository.GetPagedListAsync(tenantId, null, null, DomainStatus.Active, 1, 1)).Items?.FirstOrDefault();

        TemplateVersion? version = null;
        if (template != null)
        {
            version = ResolveActiveVersion(template);
            if (version == null)
                throw new InvalidOperationException("Publish an active template version before generating an invoice PDF.");
        }

        // Resolve or create immutable invoice snapshot
        var snapshot = await _snapshotRepository.GetByInvoiceIdAsync(invoice.Id, tenantId);
        InvoiceSnapshotDto snapshotDto;
        TemplateVersionDto versionDto;
        var refreshSnapshotTemplate = false;

        if (snapshot != null)
        {
            if (request.ForceRegenerate)
            {
                snapshotDto = await BuildSnapshotDtoAsync(invoice, tenantId);
                snapshotDto.IncludePayOnlineLink = request.IncludePayOnlineLink ?? invoice.IncludePayOnlineButton;
                snapshot.SnapshotDataJson = JsonSerializer.Serialize(snapshotDto, JsonOpts);
                refreshSnapshotTemplate = true;
            }
            else
            {
                snapshotDto = JsonSerializer.Deserialize<InvoiceSnapshotDto>(snapshot.SnapshotDataJson, JsonOpts)
                              ?? await BuildSnapshotDtoAsync(invoice, tenantId);
            }

            var hasFrozenTemplate = !string.IsNullOrWhiteSpace(snapshot.TemplateConfigJson) && snapshot.TemplateConfigJson != "{}";
            var isDraftInvoice = string.Equals(invoice.Status, "Draft", StringComparison.OrdinalIgnoreCase);

            if ((request.OverrideTemplateId.HasValue || (request.ForceRegenerate && (isDraftInvoice || !hasFrozenTemplate))) && version != null)
            {
                versionDto = MapVersionToDto(version);
                await ApplyTenantCompanyDetailsAsync(versionDto, tenantId);
                snapshot.TemplateVersionId = version.Id;
                snapshot.TemplateConfigJson = JsonSerializer.Serialize(versionDto, JsonOpts);
                refreshSnapshotTemplate = true;
            }
            else
            {
                versionDto = JsonSerializer.Deserialize<TemplateVersionDto>(snapshot.TemplateConfigJson, JsonOpts)
                             ?? (version != null ? MapVersionToDto(version) : BuildDefaultVersionDto());
            }
        }
        else
        {
            snapshotDto = await BuildSnapshotDtoAsync(invoice, tenantId);
            snapshotDto.IncludePayOnlineLink = request.IncludePayOnlineLink ?? invoice.IncludePayOnlineButton;
            versionDto = version != null ? MapVersionToDto(version) : BuildDefaultVersionDto();
            await ApplyTenantCompanyDetailsAsync(versionDto, tenantId);

            snapshot = new InvoiceSnapshot
            {
                TenantId = tenantId,
                InvoiceId = invoice.Id,
                InvoiceNumber = invoice.InvoiceNumber,
                TemplateVersionId = version?.Id ?? 0,
                SnapshotDataJson = JsonSerializer.Serialize(snapshotDto, JsonOpts),
                TemplateConfigJson = JsonSerializer.Serialize(versionDto, JsonOpts),
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = user
            };

            await _snapshotRepository.AddAsync(snapshot);
        }

        if (refreshSnapshotTemplate && snapshot != null)
        {
            await _snapshotRepository.UpdateAsync(snapshot);
        }

        // Generate PDF using immutable snapshot and template configuration
        var pdfBytes = _pdfEngine.GenerateInvoicePdf(snapshotDto, versionDto);

        // Persist to document storage
        var fileName = $"{invoice.InvoiceNumber}.pdf";
        var storagePath = await _storageService.SaveDocumentAsync(pdfBytes, fileName, "application/pdf", tenantId, ct);

        // Record or update generated document record
        var sha256 = Convert.ToHexString(SHA256.HashData(pdfBytes));

        if (existingDoc == null)
        {
            existingDoc = new GeneratedDocument
            {
                TenantId = tenantId,
                InvoiceId = invoice.Id,
                InvoiceSnapshotId = snapshot.Id,
                DocumentType = "Invoice",
                StorageProvider = Billing.Domain.Enums.DocumentStorageProvider.Local,
                StoragePath = storagePath,
                FileName = fileName,
                FileSizeBytes = pdfBytes.Length,
                ContentType = "application/pdf",
                ChecksumSha256 = sha256,
                Status = "Generated",
                CreatedAtUtc = DateTime.UtcNow
            };
            await _documentRepository.AddAsync(existingDoc);
        }
        else
        {
            existingDoc.StoragePath = storagePath;
            existingDoc.FileSizeBytes = pdfBytes.Length;
            existingDoc.ChecksumSha256 = sha256;
            existingDoc.CreatedAtUtc = DateTime.UtcNow;
            await _documentRepository.UpdateAsync(existingDoc);
        }

        await RecordAuditAsync(tenantId, "PDF Generated", "InvoiceDocument", invoice.Id.ToString(), user, $"Generated official PDF document {existingDoc.FileName} (Storage: {storagePath})", ct);

        return new InvoicePdfResponse
        {
            InvoiceId = invoice.Id,
            InvoiceNumber = invoice.InvoiceNumber,
            DocumentId = existingDoc.Id,
            FileName = existingDoc.FileName,
            DownloadUrl = $"/api/v1/invoices/{invoice.Id}/pdf",
            FileSizeBytes = existingDoc.FileSizeBytes,
            GeneratedAtUtc = existingDoc.CreatedAtUtc,
            IsHistoricalReproduction = false
        };
    }

    public Task<(byte[] FileBytes, string FileName, string ContentType)> GetInvoicePdfAsync(int invoiceId, int tenantId, CancellationToken ct = default)
    {
        return GetInvoicePdfAsync(invoiceId, tenantId, false, ct);
    }

    public async Task<(byte[] FileBytes, string FileName, string ContentType)> GetInvoicePdfAsync(int invoiceId, int tenantId, bool forceRegenerate, CancellationToken ct = default)
    {
        if (!forceRegenerate)
        {
            var existingDoc = await _documentRepository.GetByInvoiceIdAsync(invoiceId, tenantId);
            if (existingDoc != null)
            {
                try
                {
                    if (await _storageService.ExistsAsync(existingDoc.StoragePath, tenantId, ct))
                    {
                        var bytes = await _storageService.GetDocumentAsync(existingDoc.StoragePath, tenantId, ct);
                        return (bytes, existingDoc.FileName, existingDoc.ContentType);
                    }
                }
                catch (IOException)
                {
                    // The file may disappear after the existence check or be unavailable.
                    // Reproduce once below. Authorization and cancellation errors still propagate.
                }
            }
        }

        // If forceRegenerate is true or not cached physically, reproduce on-the-fly via snapshot
        var response = await GenerateInvoicePdfAsync(new GenerateInvoicePdfRequest
        {
            InvoiceId = invoiceId,
            ForceRegenerate = true
        }, tenantId, "SystemReproduction", ct);

        var freshDoc = await _documentRepository.GetByIdAsync(response.DocumentId, tenantId);
        if (freshDoc == null)
            throw new KeyNotFoundException($"Could not reproduce document for invoice ID {invoiceId}.");

        var fileBytes = await _storageService.GetDocumentAsync(freshDoc.StoragePath, tenantId, ct);
        return (fileBytes, freshDoc.FileName, freshDoc.ContentType);
    }

    public async Task<List<TemplateAuditLogDto>> GetAuditLogsAsync(int? templateId, int tenantId, CancellationToken ct = default)
    {
        var result = new List<TemplateAuditLogDto>();

        if (_auditLogRepo != null)
        {
            var templateLogs = templateId.HasValue
                ? await _auditLogRepo.GetByEntityAsync(tenantId, "InvoiceTemplate", templateId.Value.ToString(), ct)
                : (await _auditLogRepo.GetFilteredPagedAsync(tenantId, new AuditLogFilterRequest
                {
                    EntityName = "InvoiceTemplate",
                    Page = 1,
                    PageSize = 500
                }, ct)).Items;
            var documentLogs = (await _auditLogRepo.GetFilteredPagedAsync(tenantId, new AuditLogFilterRequest
            {
                EntityName = "InvoiceDocument",
                Page = 1,
                PageSize = 500
            }, ct)).Items;

            var combined = (templateLogs ?? new List<AuditLog>())
                .Concat(documentLogs ?? new List<AuditLog>())
                .Where(log => !string.Equals(log.Changes, "Automated data mutation log", StringComparison.Ordinal))
                .OrderByDescending(l => l.Timestamp)
                .ToList();

            foreach (var log in combined)
            {
                result.Add(new TemplateAuditLogDto
                {
                    Id = log.Id,
                    Event = log.Action,
                    DateAndTime = log.Timestamp,
                    PerformedBy = string.IsNullOrWhiteSpace(log.UserName) ? "Admin" : log.UserName,
                    ChangesOrResult = log.Changes ?? string.Empty,
                    TemplateVersionOrDocument = log.EntityName == "InvoiceDocument" ? $"Invoice #{log.EntityId} PDF" : $"Template #{log.EntityId}"
                });
            }
        }

        return result;
    }

    public async Task<CompanyBrandingDto> GetCompanyBrandingAsync(int tenantId, CancellationToken ct = default)
    {
        if (tenantId > 0)
        {
            await EnsurePirnavTemplatesAsync(tenantId, ct);
        }

        var template = await _templateRepository.GetDefaultTemplateAsync(tenantId)
            ?? (await _templateRepository.GetPagedListAsync(tenantId, null, null, DomainStatus.Active, 1, 1)).Items?.FirstOrDefault()
            ?? (await _templateRepository.GetPagedListAsync(tenantId, null, null, null, 1, 1)).Items?.FirstOrDefault();

        if (template == null)
        {
            var fallback = BuildDefaultVersionDto();
            return new CompanyBrandingDto
            {
                TemplateId = 0,
                TemplateName = "Default",
                Style = "Standard",
                Branding = fallback.Branding,
                CompanyDetails = fallback.CompanyDetails
            };
        }

        var dto = MapToDto(template);
        var activeVersion = dto.ActiveVersion ?? BuildDefaultVersionDto();
        var companyDetails = activeVersion.CompanyDetails ?? new CompanyDetailsConfigDto();

        if (_tenantRepository != null && tenantId > 0)
        {
            try
            {
                var tenant = await _tenantRepository.GetByIdAsync(tenantId);
                if (tenant != null)
                {
                    if (!string.IsNullOrWhiteSpace(tenant.Name))
                        companyDetails.CompanyName = tenant.Name.Trim();
                    if (string.IsNullOrWhiteSpace(companyDetails.Email) && !string.IsNullOrWhiteSpace(tenant.CompanyEmail))
                        companyDetails.Email = tenant.CompanyEmail.Trim();
                    if (string.IsNullOrWhiteSpace(companyDetails.Phone) && !string.IsNullOrWhiteSpace(tenant.Phone))
                        companyDetails.Phone = tenant.Phone.Trim();
                    if (string.IsNullOrWhiteSpace(companyDetails.AddressLine1) && !string.IsNullOrWhiteSpace(tenant.Address))
                        companyDetails.AddressLine1 = tenant.Address.Trim();
                    if (string.IsNullOrWhiteSpace(companyDetails.TaxId) && !string.IsNullOrWhiteSpace(tenant.TaxId))
                        companyDetails.TaxId = tenant.TaxId.Trim().ToUpperInvariant();
                }
            }
            catch
            {
                // Non-blocking tenant lookup
            }
        }

        return new CompanyBrandingDto
        {
            TemplateId = dto.Id,
            TemplateName = dto.Name,
            Style = dto.Style.ToString(),
            Branding = activeVersion.Branding,
            CompanyDetails = companyDetails
        };
    }

    public async Task<PublicAppBrandingDto> GetPublicAppBrandingAsync(int? tenantId, CancellationToken ct = default)
    {
        var effectiveTenantId = tenantId.HasValue && tenantId.Value > 0 ? tenantId.Value : 0;
        if (effectiveTenantId <= 0 && _tenantRepository != null)
        {
            try
            {
                var tenants = await _tenantRepository.GetAllAsync();
                effectiveTenantId = tenants?.FirstOrDefault(t => string.Equals(t.Status, "Active", StringComparison.OrdinalIgnoreCase))?.Id
                    ?? tenants?.FirstOrDefault()?.Id
                    ?? 0;
            }
            catch { }
        }

        if (effectiveTenantId <= 0)
        {
            return new PublicAppBrandingDto();
        }

        var branding = await GetCompanyBrandingAsync(effectiveTenantId, ct);
        return new PublicAppBrandingDto
        {
            SidebarLogoUrl = string.IsNullOrWhiteSpace(branding.Branding?.SidebarLogoUrl) ? null : branding.Branding.SidebarLogoUrl,
            PortalLogoUrl = string.IsNullOrWhiteSpace(branding.Branding?.PortalLogoUrl) ? null : branding.Branding.PortalLogoUrl,
            AppBrandName = string.IsNullOrWhiteSpace(branding.Branding?.AppBrandName) ? null : branding.Branding.AppBrandName.Trim(),
            AppBrandSubtitle = string.IsNullOrWhiteSpace(branding.Branding?.AppBrandSubtitle) ? null : branding.Branding.AppBrandSubtitle.Trim()
        };
    }

    public async Task<CompanyBrandingDto> UpdateCompanyBrandingAsync(UpdateCompanyBrandingRequest request, int tenantId, string user, CancellationToken ct = default)
    {
        if (tenantId > 0)
        {
            await EnsurePirnavTemplatesAsync(tenantId, ct);
        }

        var template = await _templateRepository.GetDefaultTemplateAsync(tenantId)
            ?? (await _templateRepository.GetPagedListAsync(tenantId, null, null, DomainStatus.Active, 1, 1)).Items?.FirstOrDefault()
            ?? (await _templateRepository.GetPagedListAsync(tenantId, null, null, null, 1, 1)).Items?.FirstOrDefault();

        if (template == null)
        {
            throw new KeyNotFoundException("No template found for the current workspace.");
        }

        var dto = MapToDto(template);
        var activeVersion = dto.ActiveVersion ?? BuildDefaultVersionDto();

        var existingBranding = activeVersion.Branding ?? new BrandingConfigDto();
        var incoming = request.Branding;
        var isInvoiceLogoUpdate = incoming?.LogoUrl != null || incoming?.LogoName != null;
        var mergedBranding = incoming == null
            ? existingBranding
            : new BrandingConfigDto
            {
                LogoUrl = incoming.LogoUrl ?? existingBranding.LogoUrl,
                LogoName = incoming.LogoUrl == null ? existingBranding.LogoName : incoming.LogoName,
                SidebarLogoUrl = incoming.SidebarLogoUrl == null
                    ? existingBranding.SidebarLogoUrl
                    : (string.IsNullOrWhiteSpace(incoming.SidebarLogoUrl) ? string.Empty : incoming.SidebarLogoUrl),

                SidebarLogoName = incoming.SidebarLogoUrl == null
                    ? existingBranding.SidebarLogoName
                    : (string.IsNullOrWhiteSpace(incoming.SidebarLogoUrl) ? string.Empty : incoming.SidebarLogoName),
                PortalLogoUrl = incoming.PortalLogoUrl == null
                    ? existingBranding.PortalLogoUrl
                    : (string.IsNullOrWhiteSpace(incoming.PortalLogoUrl) ? string.Empty : incoming.PortalLogoUrl),

                PortalLogoName = incoming.PortalLogoUrl == null
                    ? existingBranding.PortalLogoName
                    : (string.IsNullOrWhiteSpace(incoming.PortalLogoUrl) ? string.Empty : incoming.PortalLogoName),
                AppBrandName = incoming.AppBrandName == null
                    ? existingBranding.AppBrandName
                    : (string.IsNullOrWhiteSpace(incoming.AppBrandName) ? string.Empty : incoming.AppBrandName.Trim()),

                AppBrandSubtitle = incoming.AppBrandSubtitle == null
                    ? existingBranding.AppBrandSubtitle
                    : (string.IsNullOrWhiteSpace(incoming.AppBrandSubtitle) ? string.Empty : incoming.AppBrandSubtitle.Trim()),
                LogoPosition = isInvoiceLogoUpdate && !string.IsNullOrWhiteSpace(incoming.LogoPosition) ? incoming.LogoPosition : existingBranding.LogoPosition,
                LogoWidth = isInvoiceLogoUpdate && incoming.LogoWidth > 0 ? incoming.LogoWidth : existingBranding.LogoWidth,
                PrimaryColor = !string.IsNullOrWhiteSpace(incoming.PrimaryColor) ? incoming.PrimaryColor : existingBranding.PrimaryColor,
                SecondaryColor = !string.IsNullOrWhiteSpace(incoming.SecondaryColor) ? incoming.SecondaryColor : existingBranding.SecondaryColor,
                AccentColor = !string.IsNullOrWhiteSpace(incoming.AccentColor) ? incoming.AccentColor : existingBranding.AccentColor,
                FontFamily = !string.IsNullOrWhiteSpace(incoming.FontFamily) ? incoming.FontFamily : existingBranding.FontFamily,
                LogoWidthMm = incoming.LogoWidthMm > 0 ? incoming.LogoWidthMm : existingBranding.LogoWidthMm,
                LogoHeightMm = incoming.LogoHeightMm > 0 ? incoming.LogoHeightMm : existingBranding.LogoHeightMm
            };
        var layout = activeVersion.Layout;
        if (!string.IsNullOrWhiteSpace(mergedBranding.LogoUrl))
        {
            layout.ShowLogo = true;
        }

        var updateRequest = new UpdateTemplateRequest
        {
            Name = dto.Name,
            Description = dto.Description,
            Style = dto.Style,
            ChangeDescription = "Updated company logo and branding",
            Branding = mergedBranding,
            CompanyDetails = request.CompanyDetails ?? activeVersion.CompanyDetails,
            Layout = layout,
            PaymentInstructions = activeVersion.PaymentInstructions,
            Terms = activeVersion.Terms,
            Sections = activeVersion.Layout?.Sections ?? new Dictionary<string, bool>()
        };

        var updated = await UpdateTemplateCoreAsync(
            dto.Id,
            updateRequest,
            tenantId,
            user,
            allowProtectedCompanySync: true,
            ct,
            validateCompanyDetails: request.CompanyDetails != null,
            validatePaymentInstructions: false,
            validateTerms: false);

        var newestVersion = updated.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
        if (newestVersion != null && !newestVersion.IsCurrent)
        {
            updated = await ActivateTemplateAsync(updated.Id, newestVersion.VersionNumber, tenantId, user, ct);
        }

        if (_tenantRepository != null && request.CompanyDetails != null)
        {
            try
            {
                var tenant = await _tenantRepository.GetByIdAsync(tenantId);
                if (tenant != null)
                {
                    if (!string.IsNullOrWhiteSpace(request.CompanyDetails.CompanyName))
                        tenant.Name = request.CompanyDetails.CompanyName.Trim();
                    if (!string.IsNullOrWhiteSpace(request.CompanyDetails.Email))
                        tenant.CompanyEmail = request.CompanyDetails.Email.Trim();
                    if (!string.IsNullOrWhiteSpace(request.CompanyDetails.Phone))
                        tenant.Phone = request.CompanyDetails.Phone.Trim();
                    tenant.TaxId = string.IsNullOrWhiteSpace(request.CompanyDetails.TaxId)
                        ? null
                        : request.CompanyDetails.TaxId.Trim().ToUpperInvariant();
                    if (!string.IsNullOrWhiteSpace(request.CompanyDetails.AddressLine1))
                        tenant.Address = request.CompanyDetails.AddressLine1.Trim();
                    tenant.UpdatedAtUtc = DateTime.UtcNow;
                    await _tenantRepository.UpdateAsync(tenant);
                }
            }
            catch
            {
                // Non-blocking tenant sync
            }
        }

        var updatedVersion = updated.ActiveVersion ?? activeVersion;
        return new CompanyBrandingDto
        {
            TemplateId = updated.Id,
            TemplateName = updated.Name,
            Style = updated.Style.ToString(),
            Branding = updatedVersion.Branding,
            CompanyDetails = updatedVersion.CompanyDetails
        };
    }

    public async Task<TenantTemplateSelectionsDto> GetTemplateSelectionsAsync(int tenantId, CancellationToken ct = default)
    {
        if (tenantId > 0)
        {
            await EnsurePirnavTemplatesAsync(tenantId, ct);
        }

        var pref = _preferenceRepository != null
            ? await _preferenceRepository.GetByTenantIdAsync(tenantId, ct)
            : null;

        var protectedDefault = await ResolveProtectedDefaultTemplateAsync(tenantId);
        var defaultTemplate = await _templateRepository.GetDefaultTemplateAsync(tenantId);

        var useProtected = pref == null
            ? (defaultTemplate == null || IsProtectedDefaultTemplate(defaultTemplate))
            : pref.InvoiceUseProtectedDefault;

        InvoiceTemplate? selectedInvoiceTemplate = null;
        if (useProtected)
        {
            selectedInvoiceTemplate = protectedDefault ?? defaultTemplate;
        }
        else if (pref?.InvoiceTemplateId.HasValue == true)
        {
            selectedInvoiceTemplate = await _templateRepository.GetByIdAsync(pref.InvoiceTemplateId.Value, tenantId, includeVersions: true);
            if (selectedInvoiceTemplate == null || selectedInvoiceTemplate.Status == DomainStatus.Archived)
            {
                useProtected = true;
                selectedInvoiceTemplate = protectedDefault ?? defaultTemplate;
            }
        }
        else
        {
            selectedInvoiceTemplate = defaultTemplate ?? protectedDefault;
            if (selectedInvoiceTemplate != null)
                useProtected = IsProtectedDefaultTemplate(selectedInvoiceTemplate);
        }

        InvoiceTemplate? selectedQuotationTemplate = null;
        if (pref?.QuotationTemplateId.HasValue == true)
        {
            var candidate = await _templateRepository.GetByIdAsync(pref.QuotationTemplateId.Value, tenantId, includeVersions: true);
            if (candidate != null && candidate.Status != DomainStatus.Archived)
                selectedQuotationTemplate = candidate;
        }

        return new TenantTemplateSelectionsDto
        {
            InvoiceTemplateId = selectedInvoiceTemplate?.Id,
            InvoiceTemplateName = selectedInvoiceTemplate?.Name ?? "Default Invoice Template",
            InvoiceUseProtectedDefault = useProtected,
            ProtectedDefaultTemplateId = protectedDefault?.Id,
            ProtectedDefaultTemplateName = protectedDefault?.Name ?? "Standard Default Invoice",
            InvoiceSelectedTemplate = selectedInvoiceTemplate != null ? MapToDto(selectedInvoiceTemplate) : null,
            QuotationTemplateId = selectedQuotationTemplate?.Id,
            QuotationTemplateName = selectedQuotationTemplate?.Name ?? "Default Quotation Layout",
            QuotationUsesDefault = selectedQuotationTemplate == null,
            QuotationSelectedTemplate = selectedQuotationTemplate != null ? MapToDto(selectedQuotationTemplate) : null
        };
    }

    public async Task<TenantTemplateSelectionsDto> SelectTemplateForDocumentAsync(SelectDocumentTemplateRequest request, int tenantId, string user, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var docType = (request.DocumentType ?? string.Empty).Trim();
        var isInvoice = string.Equals(docType, "Invoice", StringComparison.OrdinalIgnoreCase);
        var isQuotation = string.Equals(docType, "Quotation", StringComparison.OrdinalIgnoreCase);
        if (!isInvoice && !isQuotation)
            throw new InvalidOperationException("DocumentType must be either 'Invoice' or 'Quotation'.");

        if (tenantId > 0)
        {
            await EnsurePirnavTemplatesAsync(tenantId, ct);
        }

        var existingPref = _preferenceRepository != null
            ? await _preferenceRepository.GetByTenantIdAsync(tenantId, ct)
            : null;

        var pref = new TenantDocumentPreference
        {
            TenantId = tenantId,
            InvoiceTemplateId = existingPref?.InvoiceTemplateId,
            InvoiceUseProtectedDefault = existingPref?.InvoiceUseProtectedDefault ?? true,
            QuotationTemplateId = existingPref?.QuotationTemplateId,
            UpdatedAtUtc = DateTime.UtcNow,
            UpdatedBy = user
        };

        if (isInvoice)
        {
            if (request.ResetToDefault || !request.TemplateId.HasValue)
            {
                var protectedDefault = await ResolveProtectedDefaultTemplateAsync(tenantId);
                pref.InvoiceUseProtectedDefault = true;
                pref.InvoiceTemplateId = protectedDefault?.Id;
                if (protectedDefault != null)
                {
                    await _templateRepository.ClearDefaultTemplateAsync(tenantId, protectedDefault.Id, ct);
                    var activeVer = ResolveActiveVersion(protectedDefault)
                        ?? protectedDefault.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
                    protectedDefault.IsDefault = true;
                    protectedDefault.Status = DomainStatus.Active;
                    if (activeVer != null)
                    {
                        activeVer.Status = DomainStatus.Active;
                        protectedDefault.ActiveVersionId = activeVer.Id;
                        protectedDefault.CurrentVersionNumber = activeVer.VersionNumber;
                    }
                    protectedDefault.UpdatedAtUtc = DateTime.UtcNow;
                    protectedDefault.UpdatedBy = user;
                    await _templateRepository.UpdateAsync(protectedDefault);
                }
                await RecordAuditAsync(tenantId, "Invoice Template Reset to Default", "InvoiceTemplate", (protectedDefault?.Id ?? 0).ToString(), user, "Restored protected default invoice template.", ct);
            }
            else
            {
                var template = await GetSelectableTemplateAsync(request.TemplateId.Value, tenantId);

                template.Status = DomainStatus.Active;
                await _templateRepository.ClearDefaultTemplateAsync(tenantId, template.Id, ct);
                template.IsDefault = true;
                template.UpdatedAtUtc = DateTime.UtcNow;
                template.UpdatedBy = user;
                await _templateRepository.UpdateAsync(template);

                pref.InvoiceTemplateId = template.Id;
                pref.InvoiceUseProtectedDefault = IsProtectedDefaultTemplate(template);

                await RecordAuditAsync(tenantId, "Invoice Template Selected", "InvoiceTemplate", template.Id.ToString(), user, $"Selected template '{template.Name}' for future Invoices.", ct);
            }
        }
        else
        {
            if (request.ResetToDefault || !request.TemplateId.HasValue)
            {
                pref.QuotationTemplateId = null;
                await RecordAuditAsync(tenantId, "Quotation Template Reset to Default", "InvoiceTemplate", "0", user, "Restored built-in default Quotation layout.", ct);
            }
            else
            {
                var template = await GetSelectableTemplateAsync(request.TemplateId.Value, tenantId);

                if (template.Status != DomainStatus.Active)
                {
                    template.Status = DomainStatus.Active;
                    template.UpdatedAtUtc = DateTime.UtcNow;
                    template.UpdatedBy = user;
                    await _templateRepository.UpdateAsync(template);
                }

                pref.QuotationTemplateId = template.Id;
                await RecordAuditAsync(tenantId, "Quotation Template Selected", "InvoiceTemplate", template.Id.ToString(), user, $"Selected template '{template.Name}' for future Quotations.", ct);
            }
        }

        if (_preferenceRepository != null)
        {
            await _preferenceRepository.UpsertAsync(pref, ct);
        }

        return await GetTemplateSelectionsAsync(tenantId, ct);
    }

    private async Task<InvoiceTemplate> GetSelectableTemplateAsync(int templateId, int tenantId)
    {
        var template = await _templateRepository.GetByIdAsync(templateId, tenantId, includeVersions: true);
        if (template == null || template.Status == DomainStatus.Archived)
            throw new KeyNotFoundException($"Template with ID {templateId} not found.");
        if (template.Status == DomainStatus.Inactive)
            throw new InvalidOperationException("Inactive templates cannot be selected. Activate the template first.");

        var activeVer = ResolveActiveVersion(template)
            ?? template.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
        if (activeVer != null && activeVer.Status != DomainStatus.Active)
        {
            activeVer.Status = DomainStatus.Active;
            await _templateRepository.UpdateVersionAsync(activeVer);
            template.ActiveVersionId = activeVer.Id;
            template.CurrentVersionNumber = activeVer.VersionNumber;
        }

        return template;
    }

    public async Task<byte[]> GetQuotationPdfBytesAsync(Quotation quotation, int tenantId, bool freezeIfIssued = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(quotation);

        var engine = _quotationPdfEngine ?? throw new InvalidOperationException("Quotation PDF engine is not configured.");
        var tenant = quotation.Tenant ?? (_tenantRepository != null ? await _tenantRepository.GetByIdAsync(tenantId) : null);

        if (quotation.Status != Domain.Enums.QuotationStatus.Draft && !string.IsNullOrWhiteSpace(quotation.TemplateConfigJson))
        {
            if (string.Equals(quotation.TemplateConfigJson, "__BUILT_IN_DEFAULT__", StringComparison.Ordinal))
            {
                return engine.GenerateQuotationPdf(quotation, tenant, null);
            }

            var frozenVersion = DeserializeConfig<TemplateVersionDto>(quotation.TemplateConfigJson);
            return engine.GenerateQuotationPdf(quotation, tenant, frozenVersion);
        }

        TemplateVersionDto? versionDto = null;
        int? selectedTemplateId = null;
        int? selectedVersionId = null;

        if (_preferenceRepository != null)
        {
            var pref = await _preferenceRepository.GetByTenantIdAsync(tenantId, ct);
            if (pref?.QuotationTemplateId.HasValue == true)
            {
                var template = await _templateRepository.GetByIdAsync(pref.QuotationTemplateId.Value, tenantId, includeVersions: true);
                if (template != null && template.Status != DomainStatus.Archived)
                {
                    var version = ResolveActiveVersion(template)
                        ?? template.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
                    if (version != null)
                    {
                        selectedTemplateId = template.Id;
                        selectedVersionId = version.Id;
                        versionDto = MapVersionToDto(version, true);
                    }
                }
            }
        }

        if (freezeIfIssued && quotation.Status != Domain.Enums.QuotationStatus.Draft && string.IsNullOrWhiteSpace(quotation.TemplateConfigJson))
        {
            quotation.TemplateId = selectedTemplateId;
            quotation.TemplateVersionId = selectedVersionId;
            quotation.TemplateConfigJson = versionDto != null
                ? JsonSerializer.Serialize(versionDto, JsonOpts)
                : "__BUILT_IN_DEFAULT__";

            if (_quotationRepository != null)
            {
                try
                {
                    var tracked = await _quotationRepository.GetByIdForUpdateAsync(quotation.Id, tenantId);
                    if (tracked != null && string.IsNullOrWhiteSpace(tracked.TemplateConfigJson))
                    {
                        tracked.TemplateId = quotation.TemplateId;
                        tracked.TemplateVersionId = quotation.TemplateVersionId;
                        tracked.TemplateConfigJson = quotation.TemplateConfigJson;
                        await _quotationRepository.UpdateAsync(tracked);
                    }
                }
                catch
                {
                    // Non-blocking snapshot freeze if already detached/in-memory in unit test
                }
            }
        }

        return engine.GenerateQuotationPdf(quotation, tenant, versionDto);
    }

    private async Task RecordAuditAsync(int tenantId, string action, string entityName, string entityId, string user, string changes, CancellationToken ct)
    {
        if (_auditLogRepo == null) return;
        try
        {
            var log = new AuditLog
            {
                TenantId = tenantId,
                Action = action,
                EntityName = entityName,
                EntityId = entityId,
                UserName = user,
                Timestamp = DateTime.UtcNow,
                Changes = changes
            };
            await _auditLogRepo.AddAsync(log, ct);
        }
        catch
        {
            // Do not fail primary flow on audit logging
        }
    }

    #region Helpers & Mappers

    private async Task<InvoiceSnapshotDto> BuildSnapshotDtoAsync(Invoice invoice, int tenantId)
    {
        var sourceQuotation = invoice.QuotationId.HasValue && _quotationRepository != null
            ? await _quotationRepository.GetByIdAsync(invoice.QuotationId.Value, tenantId)
            : null;

        var customer = invoice.Customer ?? sourceQuotation?.Customer;
        var currency = !string.IsNullOrWhiteSpace(invoice.Currency)
            ? invoice.GetCurrency()
            : (!string.IsNullOrWhiteSpace(sourceQuotation?.CurrencyCode)
                ? sourceQuotation.CurrencyCode.Trim().ToUpperInvariant()
                : (!string.IsNullOrWhiteSpace(customer?.Currency) ? customer.Currency.Trim().ToUpperInvariant() : "INR"));
        var baseCurrency = !string.IsNullOrWhiteSpace(invoice.BaseCurrencyCode)
            ? invoice.BaseCurrencyCode.Trim().ToUpperInvariant()
            : (!string.IsNullOrWhiteSpace(sourceQuotation?.BaseCurrencyCode) ? sourceQuotation.BaseCurrencyCode.Trim().ToUpperInvariant() : "INR");
        var exchangeRate = invoice.ExchangeRate > 0m ? invoice.ExchangeRate : (sourceQuotation?.ExchangeRate > 0m ? sourceQuotation.ExchangeRate : 1m);
        var billingAddress = FormatCustomerBillingAddress(customer);

        var orderedItems = (invoice.Items?.Count > 0
                ? invoice.Items.OrderBy(i => i.SortOrder).ThenBy(i => i.Id).Select(i => new InvoiceItemSnapshotDto
                {
                    ItemId = i.Id,
                    ItemName = !string.IsNullOrWhiteSpace(i.Product?.Name) ? i.Product.Name : (!string.IsNullOrWhiteSpace(i.Description) ? i.Description : "Product Item"),
                    Description = i.Description ?? i.Product?.Description,
                    HsnSacCode = i.HSNSAC,
                    Quantity = i.Quantity,
                    Unit = i.Product?.Unit ?? "Unit",
                    UnitPrice = i.UnitPrice,
                    DiscountType = i.DiscountType,
                    DiscountRate = i.DiscountRate,
                    DiscountAmount = i.DiscountAmount,
                    TaxType = i.TaxType,
                    TaxRatePercent = i.TaxRate ?? 0m,
                    TaxAmount = i.TaxAmount,
                    LineTotal = i.TotalAmount
                }).ToList()
                : sourceQuotation?.Items.Select(q => new InvoiceItemSnapshotDto
                {
                    ItemId = q.Id,
                    ItemName = !string.IsNullOrWhiteSpace(q.Product?.Name) ? q.Product.Name : (!string.IsNullOrWhiteSpace(q.Description) ? q.Description : "Product Item"),
                    Description = q.Description ?? q.Product?.Description,
                    HsnSacCode = q.HSNSAC,
                    Quantity = q.Quantity,
                    Unit = q.Product?.Unit ?? "Unit",
                    UnitPrice = q.UnitPrice,
                    DiscountType = q.DiscountType,
                    DiscountRate = q.DiscountRate,
                    DiscountAmount = q.DiscountAmount,
                    TaxType = q.TaxType,
                    TaxRatePercent = q.TaxRate ?? 0m,
                    TaxAmount = q.TaxAmount,
                    LineTotal = q.TotalAmount
                }).ToList()) ?? new List<InvoiceItemSnapshotDto>();

        var (taxBreakdowns, isInterState) = await BuildTaxBreakdownsAsync(invoice, tenantId);

        return new InvoiceSnapshotDto
        {
            InvoiceId = invoice.Id,
            TenantId = invoice.TenantId,
            InvoiceNumber = invoice.InvoiceNumber,
            IssueDate = invoice.InvoiceDate,
            DueDate = invoice.DueDate ?? invoice.InvoiceDate.AddDays(30),
            Status = invoice.Status,
            Currency = currency,
            CurrencySymbol = CurrencyCatalog.GetSymbol(currency),
            BaseCurrencyCode = baseCurrency,
            ExchangeRate = exchangeRate,
            OriginalSubtotal = invoice.OriginalSubtotal > 0m ? invoice.OriginalSubtotal : sourceQuotation?.OriginalSubtotal,
            OriginalTotalDiscount = invoice.OriginalDiscountAmount > 0m ? invoice.OriginalDiscountAmount : sourceQuotation?.OriginalDiscountAmount,
            OriginalTotalTax = invoice.OriginalTaxAmount > 0m ? invoice.OriginalTaxAmount : sourceQuotation?.OriginalTaxAmount,
            OriginalTotalAdditionalCharges = invoice.OriginalChargesAmount > 0m ? invoice.OriginalChargesAmount : sourceQuotation?.OriginalChargesAmount,
            OriginalGrandTotal = invoice.OriginalTotalAmount > 0m ? invoice.OriginalTotalAmount : sourceQuotation?.OriginalTotalAmount,
            ExchangeRateProvider = invoice.ExchangeRateProvider ?? sourceQuotation?.ExchangeRateProvider,
            ExchangeRateTimestamp = invoice.ExchangeRateTimestamp ?? sourceQuotation?.ExchangeRateTimestamp,
            Reference = !string.IsNullOrWhiteSpace(invoice.Reference) ? invoice.Reference : sourceQuotation?.QuoteNumber,
            Notes = !string.IsNullOrWhiteSpace(invoice.Notes) ? invoice.Notes : sourceQuotation?.Notes,
            TermsAndConditions = !string.IsNullOrWhiteSpace(invoice.TermsAndConditions) ? invoice.TermsAndConditions : sourceQuotation?.TermsAndConditions,
            RoundingAmount = invoice.RoundingAmount,
            IsInterState = isInterState,
            Customer = new CustomerSnapshotDto
            {
                CustomerId = invoice.CustomerId,
                CustomerName = !string.IsNullOrWhiteSpace(customer?.CompanyName) ? customer.CompanyName : (customer?.Name ?? "Valued Customer"),
                CustomerCode = customer?.CustomerCode,
                Email = customer?.Email,
                Phone = customer?.Phone,
                TaxId = customer?.TaxId,
                BillingAddress = billingAddress,
                ShippingAddress = billingAddress
            },
            Items = orderedItems,
            Subtotal = invoice.Subtotal,
            TotalDiscount = invoice.DiscountAmount,
            TotalTax = invoice.TaxAmount,
            TotalAdditionalCharges = invoice.ChargesAmount,
            GrandTotal = invoice.TotalAmount,
            AmountPaid = invoice.PaidAmount,
            BalanceDue = invoice.BalanceAmount,
            TaxBreakdowns = taxBreakdowns,
            AdditionalCharges = invoice.ChargesAmount > 0
                ? new List<ChargeSnapshotDto> { new() { ChargeName = "Other Charges", Amount = invoice.ChargesAmount } }
                : new List<ChargeSnapshotDto>()
        };
    }

    private static string? FormatCustomerBillingAddress(Customer? customer)
    {
        if (customer == null) return null;

        var parts = new[] { customer.Address, customer.City, customer.State, customer.PostalCode, customer.Country }
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!.Trim());

        var result = new List<string>();
        foreach (var part in parts)
        {
            if (!result.Any(existing => existing.Contains(part, StringComparison.OrdinalIgnoreCase)))
            {
                result.Add(part);
            }
        }

        return result.Count > 0 ? string.Join(", ", result) : null;
    }

    private async Task<(List<TaxBreakdownSnapshotDto> Breakdowns, bool IsInterState)> BuildTaxBreakdownsAsync(Invoice invoice, int tenantId)
    {
        var isInterState = false;
        if (_taxRepository != null)
        {
            var taxSetting = await _taxRepository.GetSettingsAsync(tenantId);
            var sellerState = taxSetting?.State?.Trim();
            var customerState = invoice.Customer?.State?.Trim();
            isInterState = !string.IsNullOrWhiteSpace(sellerState)
                           && !string.IsNullOrWhiteSpace(customerState)
                           && !string.Equals(sellerState, customerState, StringComparison.OrdinalIgnoreCase);
        }

        if (invoice.TaxAmount <= 0m)
        {
            return (new List<TaxBreakdownSnapshotDto>(), isInterState);
        }

        var ratedItems = invoice.Items.Where(i => (i.TaxRate ?? 0m) > 0m).ToList();
        if (ratedItems.Count > 0)
        {
            var itemTaxSum = ratedItems.Sum(i => i.TaxAmount);
            if (itemTaxSum > 0m)
            {
                var groups = new Dictionary<(string Name, decimal Rate), (decimal Taxable, decimal Amount)>();
                foreach (var item in ratedItems)
                {
                    var rate = item.TaxRate!.Value;
                    var itemTaxable = Math.Round(Math.Max(0m, item.TotalAmount - item.TaxAmount), 2, MidpointRounding.AwayFromZero);
                    foreach (var (taxName, taxRate, taxAmt) in ParseItemTaxComponents(item.TaxType, rate, item.TaxAmount, isInterState))
                    {
                        var key = (taxName, taxRate);
                        groups[key] = groups.TryGetValue(key, out var cur)
                            ? (cur.Taxable + itemTaxable, cur.Amount + taxAmt)
                            : (itemTaxable, taxAmt);
                    }
                }

                var taxDelta = invoice.TaxAmount - itemTaxSum;
                if (taxDelta != 0m && groups.Count > 0)
                {
                    // Reconcile any invoice-level tax delta (e.g. charge taxes or rounding) onto the first bucket.
                    var firstKey = groups.Keys.First();
                    var cur = groups[firstKey];
                    groups[firstKey] = (cur.Taxable, cur.Amount + taxDelta);
                }

                var list = groups.Select(kvp => new TaxBreakdownSnapshotDto
                {
                    TaxName = kvp.Key.Name,
                    RatePercent = kvp.Key.Rate,
                    TaxableAmount = kvp.Value.Taxable,
                    TaxAmount = kvp.Value.Amount
                }).ToList();

                return (list, isInterState);
            }
        }

        var taxableAmount = Math.Max(0m, invoice.Subtotal - invoice.DiscountAmount);
        var inferredRate = taxableAmount > 0m
            ? Math.Round((invoice.TaxAmount / taxableAmount) * 100m, 2, MidpointRounding.AwayFromZero)
            : 0m;

        if (isInterState)
        {
            return (new List<TaxBreakdownSnapshotDto>
            {
                new() { TaxName = "IGST", RatePercent = inferredRate, TaxableAmount = taxableAmount, TaxAmount = invoice.TaxAmount }
            }, true);
        }

        var cgst = Math.Round(invoice.TaxAmount / 2m, 2, MidpointRounding.AwayFromZero);
        var sgst = invoice.TaxAmount - cgst;
        return (new List<TaxBreakdownSnapshotDto>
        {
            new() { TaxName = "CGST", RatePercent = inferredRate / 2m, TaxableAmount = taxableAmount, TaxAmount = cgst },
            new() { TaxName = "SGST", RatePercent = inferredRate / 2m, TaxableAmount = taxableAmount, TaxAmount = sgst }
        }, false);
    }

    private static TemplateVersionDto BuildDefaultVersionDto()
    {
        return new TemplateVersionDto
        {
            VersionNumber = 1,
            Status = ContractStatus.Active,
            Branding = new BrandingConfigDto
            {
                PrimaryColor = "#1E3A8A",
                SecondaryColor = "#3B82F6",
                AccentColor = "#10B981"
            },
            CompanyDetails = new CompanyDetailsConfigDto
            {
                CompanyName = "IBMS Billing Enterprise",
                AddressLine1 = "Business Technology Park",
                City = "Hyderabad",
                State = "Telangana",
                PostalCode = "500081",
                Country = "India",
                Email = "billing@ibms.com"
            },
            Layout = new LayoutConfigDto
            {
                ShowLogo = false,
                ShowHeader = true,
                ShowFooter = true,
                ShowTaxBreakdown = true,
                ShowPaymentInstructions = true,
                ShowTermsAndConditions = true,
                CurrencyCode = "INR",
                CurrencySymbol = "₹"
            },
            Terms = new TermsConfigDto
            {
                TermsAndConditions = "Payment due within 30 days of invoice date.",
                FooterNote = "Thank you for your business!"
            }
        };
    }

    // The publication pointer takes precedence. Resolve legacy stale numbers without rewriting history.
    private static TemplateVersion? ResolveActiveVersion(InvoiceTemplate template)
    {
        var activeVersions = template.Versions.Where(v => v.Status == DomainStatus.Active).ToList();
        return activeVersions.FirstOrDefault(v => v.Id == template.ActiveVersionId)
            ?? activeVersions.FirstOrDefault(v => v.VersionNumber == template.CurrentVersionNumber)
            ?? activeVersions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
    }

    private static bool IsProtectedDefaultTemplate(InvoiceTemplate t)
    {
        var bySystem = string.Equals(t.CreatedBy, "SystemSeed", StringComparison.OrdinalIgnoreCase)
            || string.Equals(t.CreatedBy, "System", StringComparison.OrdinalIgnoreCase);
        return bySystem && (
            string.Equals(t.Name, "Pirnav Standard Invoice", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t.Name, "Standard Corporate", StringComparison.OrdinalIgnoreCase));
    }

    private async Task<InvoiceTemplate?> ResolveProtectedDefaultTemplateAsync(int tenantId)
    {
        var (all, _) = await _templateRepository.GetPagedListAsync(tenantId, null, null, DomainStatus.Active, 1, 100);
        if (all == null || all.Count == 0)
            return null;

        return all.FirstOrDefault(t => t.IsDefault && IsProtectedDefaultTemplate(t))
            ?? all.FirstOrDefault(t => string.Equals(t.Name, "Pirnav Standard Invoice", StringComparison.OrdinalIgnoreCase))
            ?? all.FirstOrDefault(t => string.Equals(t.Name, "Standard Corporate", StringComparison.OrdinalIgnoreCase))
            ?? all.FirstOrDefault(IsProtectedDefaultTemplate);
    }

    private static List<(string Name, decimal Rate, decimal Amount)> ParseItemTaxComponents(
        string? taxType,
        decimal totalRate,
        decimal taxAmount,
        bool isInterState)
    {
        var result = new List<(string Name, decimal Rate, decimal Amount)>();
        var raw = (taxType ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(raw) && raw.Contains('+', StringComparison.Ordinal))
        {
            var parts = raw.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var parsed = new List<(string Name, decimal? Rate)>();
            foreach (var part in parts)
            {
                var match = Regex.Match(part, @"^([A-Za-z0-9 ]+?)\s+(\d+(?:\.\d+)?)\s*%?$");
                if (match.Success && decimal.TryParse(match.Groups[2].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var r))
                {
                    parsed.Add((match.Groups[1].Value.Trim(), r));
                }
                else
                {
                    parsed.Add((part, null));
                }
            }

            if (parsed.Count > 0 && parsed.All(p => p.Rate.HasValue) && parsed.Sum(p => p.Rate!.Value) > 0m)
            {
                var sumRates = parsed.Sum(p => p.Rate!.Value);
                var remaining = taxAmount;
                for (var idx = 0; idx < parsed.Count; idx++)
                {
                    var share = idx == parsed.Count - 1
                        ? remaining
                        : Math.Round(taxAmount * parsed[idx].Rate!.Value / sumRates, 2, MidpointRounding.AwayFromZero);
                    remaining -= share;
                    result.Add((parsed[idx].Name, parsed[idx].Rate!.Value, share));
                }
                return result;
            }

            if (parsed.Count > 0)
            {
                var remaining = taxAmount;
                for (var idx = 0; idx < parsed.Count; idx++)
                {
                    var share = idx == parsed.Count - 1
                        ? remaining
                        : Math.Round(taxAmount / parsed.Count, 2, MidpointRounding.AwayFromZero);
                    remaining -= share;
                    result.Add((parsed[idx].Name, 0m, share));
                }
                return result;
            }
        }

        if (!string.IsNullOrEmpty(raw) && !string.Equals(raw, "GST", StringComparison.OrdinalIgnoreCase))
        {
            result.Add((raw, totalRate, taxAmount));
            return result;
        }

        if (isInterState)
        {
            result.Add(("IGST", totalRate, taxAmount));
        }
        else
        {
            var halfRate = totalRate / 2m;
            var cgstAmount = Math.Round(taxAmount / 2m, 2, MidpointRounding.AwayFromZero);
            result.Add(("CGST", halfRate, cgstAmount));
            result.Add(("SGST", halfRate, taxAmount - cgstAmount));
        }

        return result;
    }

    private static InvoiceSnapshotDto BuildQuotationSnapshotDto(Quotation quotation, LayoutConfigDto layout)
    {
        var customer = quotation.Customer;
        var currency = !string.IsNullOrWhiteSpace(customer?.Currency) ? customer.Currency.Trim().ToUpperInvariant() : (layout.CurrencyCode ?? "INR");
        var symbol = currency switch { "USD" => "$", "EUR" => "€", "GBP" => "£", _ => "₹" };
        var billingAddress = FormatCustomerBillingAddress(customer);

        var items = (quotation.Items ?? Array.Empty<QuotationItem>())
            .OrderBy(i => i.Id)
            .Select(i => new InvoiceItemSnapshotDto
            {
                ItemId = i.Id,
                ItemName = !string.IsNullOrWhiteSpace(i.Product?.Name) ? i.Product.Name : (!string.IsNullOrWhiteSpace(i.Description) ? i.Description : "Quotation Item"),
                Description = i.Description ?? i.Product?.Description,
                HsnSacCode = i.HSNSAC,
                Quantity = i.Quantity,
                Unit = i.Product?.Unit ?? "Unit",
                UnitPrice = i.UnitPrice,
                DiscountType = i.DiscountType,
                DiscountRate = i.DiscountRate,
                DiscountAmount = i.DiscountAmount,
                TaxType = i.TaxType,
                TaxRatePercent = i.TaxRate ?? 0m,
                TaxAmount = i.TaxAmount,
                LineTotal = i.TotalAmount
            }).ToList();

        var breakdowns = new List<TaxBreakdownSnapshotDto>();
        if (quotation.TaxAmount > 0m)
        {
            var rated = items.Where(i => i.TaxRatePercent > 0m && i.TaxAmount > 0m).ToList();
            if (rated.Count > 0)
            {
                var groups = new Dictionary<(string Name, decimal Rate), (decimal Taxable, decimal Amount)>();
                foreach (var item in rated)
                {
                    var itemTaxable = Math.Round(Math.Max(0m, item.LineTotal - item.TaxAmount), 2, MidpointRounding.AwayFromZero);
                    foreach (var (taxName, taxRate, taxAmt) in ParseItemTaxComponents(item.TaxType, item.TaxRatePercent, item.TaxAmount, isInterState: false))
                    {
                        var key = (taxName, taxRate);
                        groups[key] = groups.TryGetValue(key, out var cur)
                            ? (cur.Taxable + itemTaxable, cur.Amount + taxAmt)
                            : (itemTaxable, taxAmt);
                    }
                }
                foreach (var kv in groups)
                {
                    breakdowns.Add(new TaxBreakdownSnapshotDto
                    {
                        TaxName = kv.Key.Name,
                        RatePercent = kv.Key.Rate,
                        TaxableAmount = kv.Value.Taxable,
                        TaxAmount = kv.Value.Amount
                    });
                }
            }
            else
            {
                var taxable = Math.Max(0m, quotation.Subtotal - quotation.DiscountAmount);
                var cgst = Math.Round(quotation.TaxAmount / 2m, 2, MidpointRounding.AwayFromZero);
                breakdowns.Add(new TaxBreakdownSnapshotDto { TaxName = "CGST", RatePercent = 0m, TaxableAmount = taxable, TaxAmount = cgst });
                breakdowns.Add(new TaxBreakdownSnapshotDto { TaxName = "SGST", RatePercent = 0m, TaxableAmount = taxable, TaxAmount = quotation.TaxAmount - cgst });
            }
        }

        return new InvoiceSnapshotDto
        {
            InvoiceId = quotation.Id,
            InvoiceNumber = quotation.QuoteNumber,
            TenantId = quotation.TenantId,
            DocumentType = "Quotation",
            IncludePayOnlineLink = false,
            IssueDate = quotation.QuotationDate,
            DueDate = quotation.ValidUntil > DateTime.MinValue ? quotation.ValidUntil : quotation.QuotationDate.AddDays(15),
            Status = quotation.Status.ToString(),
            Currency = currency,
            CurrencySymbol = symbol,
            Reference = quotation.Reference,
            Notes = quotation.Notes,
            TermsAndConditions = quotation.TermsAndConditions,
            Customer = new CustomerSnapshotDto
            {
                CustomerId = quotation.CustomerId,
                CustomerName = !string.IsNullOrWhiteSpace(customer?.CompanyName) ? customer.CompanyName : (customer?.Name ?? "Valued Customer"),
                CustomerCode = customer?.CustomerCode,
                Email = customer?.Email,
                Phone = customer?.Phone,
                TaxId = customer?.TaxId,
                BillingAddress = billingAddress,
                ShippingAddress = billingAddress
            },
            Items = items,
            Subtotal = quotation.Subtotal,
            TotalDiscount = quotation.DiscountAmount,
            TotalTax = quotation.TaxAmount,
            TotalAdditionalCharges = quotation.ChargesAmount,
            GrandTotal = quotation.TotalAmount,
            AmountPaid = 0m,
            BalanceDue = quotation.TotalAmount,
            TaxBreakdowns = breakdowns,
            AdditionalCharges = quotation.ChargesAmount > 0m
                ? new List<ChargeSnapshotDto> { new() { ChargeName = "Additional Charges", Amount = quotation.ChargesAmount } }
                : new List<ChargeSnapshotDto>()
        };
    }

    private static InvoiceTemplateDto MapToDto(InvoiceTemplate t)
    {
        var activeVersion = ResolveActiveVersion(t);

        return new InvoiceTemplateDto
        {
            Id = t.Id,
            TenantId = t.TenantId,
            Name = t.Name,
            Description = t.Description,
            Style = (ContractStyle)t.Style,
            Status = (ContractStatus)t.Status,
            IsDefault = t.IsDefault,
            IsProtectedDefault = false,
            CurrentVersionNumber = activeVersion?.VersionNumber ?? t.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault()?.VersionNumber ?? t.CurrentVersionNumber,
            ActiveVersionId = activeVersion?.Id,
            ActiveVersion = activeVersion != null ? MapVersionToDto(activeVersion, true) : null,
            Versions = t.Versions.OrderByDescending(v => v.VersionNumber).Select(v => MapVersionToDto(v, v == activeVersion)).ToList(),
            CreatedAtUtc = t.CreatedAtUtc,
            UpdatedAtUtc = t.UpdatedAtUtc,
            CreatedBy = t.CreatedBy,
            UpdatedBy = t.UpdatedBy
        };
    }

    private static TemplateVersionDto MapVersionToDto(TemplateVersion v, bool isCurrent = false)
    {
        return new TemplateVersionDto
        {
            Id = v.Id,
            TemplateId = v.TemplateId,
            IsCurrent = isCurrent,
            VersionNumber = v.VersionNumber,
            Status = (ContractStatus)v.Status,
            VersionDescription = v.VersionDescription,
            Branding = DeserializeConfig<BrandingConfigDto>(v.BrandingJson),
            CompanyDetails = DeserializeConfig<CompanyDetailsConfigDto>(v.CompanyDetailsJson),
            Layout = DeserializeConfig<LayoutConfigDto>(v.LayoutJson),
            PaymentInstructions = DeserializeConfig<PaymentInstructionsConfigDto>(v.PaymentInstructionsJson),
            Terms = DeserializeConfig<TermsConfigDto>(v.TermsJson),
            CreatedAtUtc = v.CreatedAtUtc,
            CreatedBy = v.CreatedBy
        };
    }

    private static T DeserializeConfig<T>(string? json) where T : new()
    {
        if (string.IsNullOrWhiteSpace(json)) return new T();
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOpts) ?? new T();
        }
        catch
        {
            return new T();
        }
    }

    #endregion
}

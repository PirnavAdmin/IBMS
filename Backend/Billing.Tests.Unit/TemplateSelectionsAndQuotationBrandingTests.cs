using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Billing.API.Controllers;
using Billing.Application.Interfaces;
using Billing.Application.Services;
using Billing.Contracts;
using Billing.Contracts.InvoiceTemplate;
using Billing.Domain.Entities;
using Billing.Domain.Enums;
using Billing.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;
using DomainStatus = Billing.Domain.Enums.TemplateStatus;
using DomainStyle = Billing.Domain.Enums.TemplateStyle;

namespace Billing.Tests.Unit;

public class TemplateSelectionsAndQuotationBrandingTests
{
    private sealed class InMemoryPreferenceStore : ITenantDocumentPreferenceRepository
    {
        public readonly Dictionary<int, TenantDocumentPreference> Store = new();

        public Task<TenantDocumentPreference?> GetByTenantIdAsync(int tenantId, CancellationToken ct = default)
        {
            Store.TryGetValue(tenantId, out var pref);
            return Task.FromResult(pref == null ? null : new TenantDocumentPreference
            {
                Id = pref.Id,
                TenantId = pref.TenantId,
                InvoiceTemplateId = pref.InvoiceTemplateId,
                InvoiceUseProtectedDefault = pref.InvoiceUseProtectedDefault,
                QuotationTemplateId = pref.QuotationTemplateId,
                UpdatedAtUtc = pref.UpdatedAtUtc,
                UpdatedBy = pref.UpdatedBy
            });
        }

        public Task<TenantDocumentPreference> UpsertAsync(TenantDocumentPreference preference, CancellationToken ct = default)
        {
            Store[preference.TenantId] = new TenantDocumentPreference
            {
                Id = preference.TenantId,
                TenantId = preference.TenantId,
                InvoiceTemplateId = preference.InvoiceTemplateId,
                InvoiceUseProtectedDefault = preference.InvoiceUseProtectedDefault,
                QuotationTemplateId = preference.QuotationTemplateId,
                UpdatedAtUtc = preference.UpdatedAtUtc,
                UpdatedBy = preference.UpdatedBy
            };
            return Task.FromResult(Store[preference.TenantId]);
        }
    }

    private static InvoiceTemplate CreateTemplateEntity(
        int id,
        int tenantId,
        string name,
        string? design,
        string primary,
        string secondary,
        string accent,
        string font = "Segoe UI",
        bool usePirnavStandard = false,
        bool isDefault = false,
        string createdBy = "TenantAdmin")
    {
        var versionId = id * 10;
        return new InvoiceTemplate
        {
            Id = id,
            TenantId = tenantId,
            Name = name,
            Style = DomainStyle.Professional,
            Status = DomainStatus.Active,
            IsDefault = isDefault,
            CurrentVersionNumber = 1,
            ActiveVersionId = versionId,
            CreatedBy = createdBy,
            Versions = new List<TemplateVersion>
            {
                new()
                {
                    Id = versionId,
                    TemplateId = id,
                    TenantId = tenantId,
                    VersionNumber = 1,
                    Status = DomainStatus.Active,
                    BrandingJson = JsonSerializer.Serialize(new BrandingConfigDto
                    {
                        PrimaryColor = primary,
                        SecondaryColor = secondary,
                        AccentColor = accent,
                        FontFamily = font,
                        LogoUrl = "/template-assets/pirnav.png",
                        LogoPosition = "left",
                        LogoWidth = 110,
                        AuthorizedSignatureName = $"{name} Signatory",
                        ShowAuthorizedSignature = true
                    }),
                    CompanyDetailsJson = JsonSerializer.Serialize(new CompanyDetailsConfigDto
                    {
                        CompanyName = $"Tenant {tenantId} Co",
                        Email = $"billing@tenant{tenantId}.test",
                        Phone = "+91 9876543210",
                        TaxId = $"36TENANT{tenantId}1Z5",
                        AddressLine1 = "100 Business Park"
                    }),
                    LayoutJson = JsonSerializer.Serialize(new LayoutConfigDto
                    {
                        UsePirnavStandardLayout = usePirnavStandard,
                        TemplateDesign = design,
                        ShowLogo = true,
                        ShowTaxBreakdown = true,
                        ShowPaymentInstructions = true,
                        ShowTermsAndConditions = true,
                        ShowCompanyTaxId = true,
                        ShowBankDetails = true,
                        HeaderLayout = "split"
                    }),
                    TermsJson = JsonSerializer.Serialize(new TermsConfigDto
                    {
                        HeaderText = $"{name} Tagline",
                        FooterNote = $"Custom footer for {name}",
                        TermsAndConditions = "1. Payment within 15 days."
                    })
                }
            }
        };
    }

    [Fact]
    public async Task IndependentSelection_AllowsDifferentTemplatesForInvoiceAndQuotation_AndResetRestoresProtectedDefault()
    {
        var templates = new List<InvoiceTemplate>
        {
            CreateTemplateEntity(1, 10, "Pirnav Standard Invoice", "Banner", "#6B2D0C", "#F6EBE3", "#D9A57F", usePirnavStandard: true, isDefault: true, createdBy: "SystemSeed"),
            CreateTemplateEntity(2, 10, "Executive Blue", "GalleryProfessional", "#24476B", "#E8EFF6", "#C87D20", font: "Arial"),
            CreateTemplateEntity(3, 10, "Classic Burgundy", "GalleryCorner", "#762F43", "#F5E9EC", "#B45309", font: "Georgia"),
        };

        var prefStore = new InMemoryPreferenceStore();
        var mockTemplateRepo = new Mock<IInvoiceTemplateRepository>();
        mockTemplateRepo.Setup(r => r.GetByIdAsync(It.IsAny<int>(), 10, true))
            .ReturnsAsync((int id, int tid, bool _) => templates.FirstOrDefault(t => t.Id == id && t.TenantId == tid));
        mockTemplateRepo.Setup(r => r.GetPagedListAsync(10, null, null, DomainStatus.Active, 1, 100))
            .ReturnsAsync((templates.Where(t => t.TenantId == 10 && t.Status == DomainStatus.Active).ToList(), 3));
        mockTemplateRepo.Setup(r => r.GetDefaultTemplateAsync(10))
            .ReturnsAsync(() => templates.FirstOrDefault(t => t.TenantId == 10 && t.IsDefault));
        mockTemplateRepo.Setup(r => r.ExistsByNameAsync(It.IsAny<string>(), 10, null))
            .ReturnsAsync((string name, int tid, int? _) => templates.Any(t => t.TenantId == tid && t.Name == name));
        mockTemplateRepo.Setup(r => r.ClearDefaultTemplateAsync(10, It.IsAny<int>(), default))
            .Callback<int, int, CancellationToken>((_, exceptId, _) =>
            {
                foreach (var item in templates.Where(t => t.TenantId == 10 && t.Id != exceptId))
                    item.IsDefault = false;
            })
            .Returns(Task.CompletedTask);

        var service = new InvoiceTemplateService(
            mockTemplateRepo.Object,
            Mock.Of<IInvoiceSnapshotRepository>(),
            Mock.Of<IGeneratedDocumentRepository>(),
            Mock.Of<IInvoiceRepository>(),
            new QuestPdfInvoiceEngine(),
            Mock.Of<IDocumentStorageService>(),
            preferenceRepository: prefStore,
            quotationPdfEngine: new QuestPdfQuotationEngine());

        // Initial state uses protected default for Invoice and default layout for Quotation
        var initial = await service.GetTemplateSelectionsAsync(10);
        Assert.True(initial.InvoiceUseProtectedDefault);
        Assert.Equal(1, initial.InvoiceTemplateId);
        Assert.True(initial.QuotationUsesDefault);
        Assert.Null(initial.QuotationTemplateId);

        // Select Executive Blue (#2) for Invoice
        var afterInv = await service.SelectTemplateForDocumentAsync(new SelectDocumentTemplateRequest { DocumentType = "Invoice", TemplateId = 2 }, 10, "AdminA");
        Assert.False(afterInv.InvoiceUseProtectedDefault);
        Assert.Equal(2, afterInv.InvoiceTemplateId);
        Assert.True(afterInv.QuotationUsesDefault);

        // Select Classic Burgundy (#3) for Quotation independently
        var afterQt = await service.SelectTemplateForDocumentAsync(new SelectDocumentTemplateRequest { DocumentType = "Quotation", TemplateId = 3 }, 10, "AdminA");
        Assert.False(afterQt.InvoiceUseProtectedDefault);
        Assert.Equal(2, afterQt.InvoiceTemplateId);
        Assert.False(afterQt.QuotationUsesDefault);
        Assert.Equal(3, afterQt.QuotationTemplateId);

        // Reset Invoice to Protected Default -> does not affect Quotation
        var afterResetInv = await service.SelectTemplateForDocumentAsync(new SelectDocumentTemplateRequest { DocumentType = "Invoice", ResetToDefault = true }, 10, "AdminA");
        Assert.True(afterResetInv.InvoiceUseProtectedDefault);
        Assert.Equal(1, afterResetInv.InvoiceTemplateId);
        Assert.Equal(3, afterResetInv.QuotationTemplateId);

        // Reset Quotation to Default -> does not affect Invoice
        var afterResetQt = await service.SelectTemplateForDocumentAsync(new SelectDocumentTemplateRequest { DocumentType = "Quotation", ResetToDefault = true }, 10, "AdminA");
        Assert.True(afterResetQt.InvoiceUseProtectedDefault);
        Assert.True(afterResetQt.QuotationUsesDefault);
        Assert.Null(afterResetQt.QuotationTemplateId);
    }

    [Fact]
    public async Task TenantIsolation_RejectsCrossTenantTemplateSelectionAndQuotationPreview()
    {
        var tenant1Template = CreateTemplateEntity(101, 1, "Tenant 1 Blue", "GalleryProfessional", "#1D4ED8", "#DBEAFE", "#F59E0B");
        var mockTemplateRepo = new Mock<IInvoiceTemplateRepository>();
        mockTemplateRepo.Setup(r => r.GetByIdAsync(101, 1, true)).ReturnsAsync(tenant1Template);
        mockTemplateRepo.Setup(r => r.GetByIdAsync(101, 2, true)).ReturnsAsync((InvoiceTemplate?)null);

        var mockQuotationRepo = new Mock<IQuotationRepository>();
        mockQuotationRepo.Setup(r => r.GetByIdAsync(55, 1)).ReturnsAsync(new Quotation { Id = 55, TenantId = 1, QuoteNumber = "QT-T1-55" });
        mockQuotationRepo.Setup(r => r.GetByIdAsync(55, 2)).ReturnsAsync((Quotation?)null);

        var service = new InvoiceTemplateService(
            mockTemplateRepo.Object,
            Mock.Of<IInvoiceSnapshotRepository>(),
            Mock.Of<IGeneratedDocumentRepository>(),
            Mock.Of<IInvoiceRepository>(),
            new QuestPdfInvoiceEngine(),
            Mock.Of<IDocumentStorageService>(),
            quotationRepository: mockQuotationRepo.Object,
            preferenceRepository: new InMemoryPreferenceStore(),
            quotationPdfEngine: new QuestPdfQuotationEngine());

        // Tenant 2 tries to select Tenant 1's template -> blocked
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.SelectTemplateForDocumentAsync(new SelectDocumentTemplateRequest { DocumentType = "Quotation", TemplateId = 101 }, 2, "Tenant2Admin"));

        // Tenant 2 tries to preview Tenant 1's quotation -> blocked
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.GeneratePreviewPdfAsync(new TemplatePreviewRequest { DocumentType = "Quotation", QuotationId = 55 }, 2));
    }

    [Fact]
    public async Task QuotationPdf_AppliesSelectedTemplateBranding_AndPreservesPreviouslySentQuotationWhenTemplateChanges()
    {
        var burgTemplate = CreateTemplateEntity(20, 1, "Classic Burgundy", "GalleryCorner", "#762F43", "#F5E9EC", "#B45309", font: "Georgia");
        var tealTemplate = CreateTemplateEntity(21, 1, "Modern Teal", "GalleryWave", "#087E8B", "#E5F4F3", "#0F766E", font: "Calibri");

        var prefStore = new InMemoryPreferenceStore();
        await prefStore.UpsertAsync(new TenantDocumentPreference { TenantId = 1, QuotationTemplateId = 20 });

        var mockTemplateRepo = new Mock<IInvoiceTemplateRepository>();
        mockTemplateRepo.Setup(r => r.GetByIdAsync(20, 1, true)).ReturnsAsync(burgTemplate);
        mockTemplateRepo.Setup(r => r.GetByIdAsync(21, 1, true)).ReturnsAsync(tealTemplate);
        mockTemplateRepo.Setup(r => r.GetPagedListAsync(1, null, null, DomainStatus.Active, 1, 100))
            .ReturnsAsync((new List<InvoiceTemplate> { burgTemplate, tealTemplate }, 2));

        var mockQuotationRepo = new Mock<IQuotationRepository>();
        var quotation = new Quotation
        {
            Id = 500,
            TenantId = 1,
            QuoteNumber = "QT-2026-0500",
            Status = QuotationStatus.Sent,
            QuotationDate = new DateTime(2026, 12, 1),
            ValidUntil = new DateTime(2026, 12, 15),
            Subtotal = 10000m,
            TaxAmount = 1800m,
            TotalAmount = 11800m,
            Customer = new Customer { Id = 1, Name = "Acme Buyer", Email = "buyer@acme.test", Address = "Hyderabad", Country = "India" },
            Items = new List<QuotationItem>
            {
                new() { Id = 1, Description = "Consulting", Quantity = 1, UnitPrice = 10000m, TaxRate = 18m, TaxAmount = 1800m, TotalAmount = 11800m }
            }
        };
        mockQuotationRepo.Setup(r => r.GetByIdForUpdateAsync(500, 1)).ReturnsAsync(quotation);
        mockQuotationRepo.Setup(r => r.UpdateAsync(quotation)).ReturnsAsync(quotation);

        var service = new InvoiceTemplateService(
            mockTemplateRepo.Object,
            Mock.Of<IInvoiceSnapshotRepository>(),
            Mock.Of<IGeneratedDocumentRepository>(),
            Mock.Of<IInvoiceRepository>(),
            new QuestPdfInvoiceEngine(),
            Mock.Of<IDocumentStorageService>(),
            quotationRepository: mockQuotationRepo.Object,
            preferenceRepository: prefStore,
            quotationPdfEngine: new QuestPdfQuotationEngine());

        // 1. Generate Sent Quotation PDF under Classic Burgundy (#20) -> freezes snapshot onto quotation
        var sentPdfBytes = await service.GetQuotationPdfBytesAsync(quotation, 1, freezeIfIssued: true);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(sentPdfBytes, 0, 5));
        Assert.Equal(20, quotation.TemplateId);
        Assert.False(string.IsNullOrWhiteSpace(quotation.TemplateConfigJson));

        // 2. Switch tenant Quotation template to Modern Teal (#21)
        await service.SelectTemplateForDocumentAsync(new SelectDocumentTemplateRequest { DocumentType = "Quotation", TemplateId = 21 }, 1, "Admin");

        // 3. Previously sent quotation still renders identically with frozen Burgundy snapshot!
        var reDownloadedSentBytes = await service.GetQuotationPdfBytesAsync(quotation, 1, freezeIfIssued: true);
        Assert.Equal(sentPdfBytes.Length, reDownloadedSentBytes.Length);

        // 4. New quotation uses the new Modern Teal (#21) template
        var newQuotation = new Quotation
        {
            Id = 501,
            TenantId = 1,
            QuoteNumber = "QT-2026-0501",
            Status = QuotationStatus.Draft,
            QuotationDate = new DateTime(2026, 12, 4),
            ValidUntil = new DateTime(2026, 12, 19),
            Subtotal = 5000m,
            TaxAmount = 900m,
            TotalAmount = 5900m,
            Customer = quotation.Customer,
            Items = quotation.Items
        };
        var newDraftBytes = await service.GetQuotationPdfBytesAsync(newQuotation, 1, freezeIfIssued: false);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(newDraftBytes, 0, 5));
        Assert.NotEqual(sentPdfBytes.Length, newDraftBytes.Length);
    }

    [Fact]
    public async Task UploadLogo_SupportsValidSvg_RejectsSpoofedPngAndScriptSvgAndUnauthorized()
    {
        var controller = new InvoiceTemplatesController(
            Mock.Of<IInvoiceTemplateService>(),
            Mock.Of<IDocumentStorageService>(),
            Mock.Of<Microsoft.Extensions.Logging.ILogger<InvoiceTemplatesController>>());

        // Unauthorized (no TenantId claim) -> Forbid
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        var validSvgBytes = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 100 40\"><rect width=\"100\" height=\"40\" fill=\"#24476B\"/></svg>");
        var svgFormFile = new FormFile(new MemoryStream(validSvgBytes), 0, validSvgBytes.Length, "file", "brand.svg");
        var forbidRes = await controller.UploadLogo(new TemplateLogoUploadForm { File = svgFormFile }, default);
        Assert.IsType<ForbidResult>(forbidRes);

        // Authenticated Tenant 2
        var user = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("TenantId", "2"), new Claim(ClaimTypes.Name, "AcmeAdmin"), new Claim(ClaimTypes.Role, "TenantAdmin") }, "mock"));
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } };

        // 1. Valid SVG passes
        var okSvg = await controller.UploadLogo(new TemplateLogoUploadForm { File = new FormFile(new MemoryStream(validSvgBytes), 0, validSvgBytes.Length, "file", "brand.svg") }, default);
        var okResult = Assert.IsType<OkObjectResult>(okSvg);
        var okPayload = Assert.IsType<ApiResponse<LogoUploadResponse>>(okResult.Value);
        Assert.StartsWith("data:image/svg+xml;base64,", okPayload.Data!.LogoUrl);

        // 2. Malicious SVG with <script> is rejected
        var xssSvgBytes = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>");
        var badSvg = await controller.UploadLogo(new TemplateLogoUploadForm { File = new FormFile(new MemoryStream(xssSvgBytes), 0, xssSvgBytes.Length, "file", "evil.svg") }, default);
        Assert.IsType<BadRequestObjectResult>(badSvg);

        // 3. Spoofed PNG (executable bytes renamed to logo.png) is rejected by magic bytes
        var spoofedBytes = Encoding.ASCII.GetBytes("MZ_FAKE_EXECUTABLE");
        var badPng = await controller.UploadLogo(new TemplateLogoUploadForm { File = new FormFile(new MemoryStream(spoofedBytes), 0, spoofedBytes.Length, "file", "fake.png") }, default);
        Assert.IsType<BadRequestObjectResult>(badPng);
    }

    [Fact]
    public void QuestPdfEngine_CustomizableGalleryDesignAndProtectedDefault_BothRenderValidPdfsAndPreserveDefaultOutput()
    {
        var engine = new QuestPdfInvoiceEngine();
        var snapshot = new InvoiceSnapshotDto
        {
            InvoiceId = 77,
            TenantId = 2,
            InvoiceNumber = "INV-2026-0077",
            IssueDate = new DateTime(2026, 12, 4),
            DueDate = new DateTime(2026, 12, 19),
            Status = "Issued",
            Currency = "INR",
            CurrencySymbol = "₹",
            Customer = new CustomerSnapshotDto { CustomerId = 1, CustomerName = "Beta Industries", BillingAddress = "Madhapur, Hyderabad", Email = "ap@beta.test" },
            Items = new List<InvoiceItemSnapshotDto>
            {
                new() { ItemId = 1, ItemName = "Platform License", Description = "Annual tier", Quantity = 1, UnitPrice = 25000m, TaxRatePercent = 18m, TaxAmount = 4500m, LineTotal = 29500m }
            },
            Subtotal = 25000m,
            TotalTax = 4500m,
            GrandTotal = 29500m,
            BalanceDue = 29500m
        };

        var protectedDefaultTemplate = new TemplateVersionDto
        {
            Branding = new BrandingConfigDto { PrimaryColor = "#6B2D0C", SecondaryColor = "#F7EDE5", LogoUrl = "/template-assets/pirnav.png", LogoPosition = "right" },
            CompanyDetails = new CompanyDetailsConfigDto { CompanyName = "Pirnav Software Solutions Pvt. Ltd.", Email = "info@pirnav.com" },
            Layout = new LayoutConfigDto { UsePirnavStandardLayout = true, ShowLogo = true, ShowTermsAndConditions = true },
            Terms = new TermsConfigDto { TermsAndConditions = "Standard terms", FooterNote = "Thank you for choosing us! This is a system-generated invoice and does not require a physical signature." }
        };

        var customGalleryTemplate = new TemplateVersionDto
        {
            Branding = new BrandingConfigDto
            {
                PrimaryColor = "#24476B",
                SecondaryColor = "#E8EFF6",
                AccentColor = "#C87D20",
                FontFamily = "Georgia",
                LogoUrl = "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 80 30\"><rect width=\"80\" height=\"30\" fill=\"#24476B\"/></svg>")),
                LogoPosition = "center",
                LogoWidth = 120,
                AuthorizedSignatureName = "Jane Doe, CFO",
                ShowAuthorizedSignature = true
            },
            CompanyDetails = new CompanyDetailsConfigDto { CompanyName = "Northstar Consulting", TaxId = "36NORTH1234A1Z5", Email = "finance@northstar.test" },
            Layout = new LayoutConfigDto { TemplateDesign = "GalleryProfessional", HeaderLayout = "banner", ShowLogo = true, ShowCompanyTaxId = true, ShowBankDetails = true, ShowTermsAndConditions = true },
            PaymentInstructions = new PaymentInstructionsConfigDto { BankName = "HDFC Bank", AccountNumber = "1234567890", IfscCode = "HDFC0001234", UpiId = "northstar@hdfcbank" },
            Terms = new TermsConfigDto { HeaderText = "Trusted Advisory", FooterNote = "Custom branded footer", TermsAndConditions = "Pay within 15 days." }
        };

        var protectedBytes = engine.GenerateInvoicePdf(snapshot, protectedDefaultTemplate);
        var customBytes = engine.GenerateInvoicePdf(snapshot, customGalleryTemplate);

        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(protectedBytes, 0, 5));
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(customBytes, 0, 5));
        Assert.NotEqual(protectedBytes.Length, customBytes.Length);
    }

    [Fact]
    public async Task DefaultSystemTemplate_IsEditableDirectly_AndDeleteIsBlockedWhenDefault_WhileDuplicateCreatesCopy()
    {
        var defaultTemplate = CreateTemplateEntity(1, 5, "Pirnav Standard Invoice", "Banner", "#6B2D0C", "#F6EBE3", "#D9A57F", usePirnavStandard: true, isDefault: true, createdBy: "SystemSeed");
        InvoiceTemplate? addedDuplicate = null;

        var mockTemplateRepo = new Mock<IInvoiceTemplateRepository>();
        mockTemplateRepo.Setup(r => r.GetByIdAsync(1, 5, true)).ReturnsAsync(defaultTemplate);
        mockTemplateRepo.Setup(r => r.ExistsByNameAsync(It.IsAny<string>(), 5, It.IsAny<int?>())).ReturnsAsync(false);
        mockTemplateRepo.Setup(r => r.AddAsync(It.IsAny<InvoiceTemplate>()))
            .Callback<InvoiceTemplate>(t => { t.Id = 99; addedDuplicate = t; })
            .Returns(Task.CompletedTask);
        mockTemplateRepo.Setup(r => r.AddVersionAsync(It.IsAny<TemplateVersion>())).Returns(Task.CompletedTask);
        mockTemplateRepo.Setup(r => r.UpdateAsync(It.IsAny<InvoiceTemplate>())).Returns(Task.CompletedTask);

        var service = new InvoiceTemplateService(
            mockTemplateRepo.Object,
            Mock.Of<IInvoiceSnapshotRepository>(),
            Mock.Of<IGeneratedDocumentRepository>(),
            Mock.Of<IInvoiceRepository>(),
            new QuestPdfInvoiceEngine(),
            Mock.Of<IDocumentStorageService>(),
            preferenceRepository: new InMemoryPreferenceStore(),
            quotationPdfEngine: new QuestPdfQuotationEngine());

        // Direct update succeeds and template is not marked protected
        var updated = await service.UpdateTemplateAsync(1, new UpdateTemplateRequest { Name = "Pirnav Standard Invoice", Style = Billing.Contracts.InvoiceTemplate.TemplateStyle.Professional }, 5, "Admin");
        Assert.False(updated.IsProtectedDefault);

        // Default template still cannot be deactivated or deleted while set as default
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeactivateTemplateAsync(1, 5, "Admin"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteTemplateAsync(1, 5, "Admin"));

        // Duplicating creates a customizable copy with UsePirnavStandardLayout cleared
        var copy = await service.DuplicateTemplateAsync(1, new DuplicateTemplateRequest { NewTemplateName = "Pirnav Copy" }, 5, "Admin");
        Assert.False(copy.IsProtectedDefault);
        Assert.NotNull(addedDuplicate);
        Assert.NotNull(copy.ActiveVersion ?? copy.Versions.FirstOrDefault());
        var clonedVer = copy.Versions.First();
        Assert.False(clonedVer.Layout.UsePirnavStandardLayout);
        Assert.Equal("GalleryStandard", clonedVer.Layout.TemplateDesign);
    }

    [Fact]
    public async Task InactiveTemplate_CannotBeSelected_AndDeletingSelectedQuotationTemplateResetsPreference()
    {
        var inactiveTemplate = CreateTemplateEntity(7, 5, "Paused Design", "GalleryCompact", "#343A40", "#ECEFF1", "#4B5563");
        inactiveTemplate.Status = DomainStatus.Inactive;
        var activeQuoteTemplate = CreateTemplateEntity(8, 5, "Active Quote Design", "GalleryStandard", "#087E8B", "#E5F4F3", "#0F766E");

        var prefStore = new InMemoryPreferenceStore();
        await prefStore.UpsertAsync(new TenantDocumentPreference { TenantId = 5, QuotationTemplateId = 8, InvoiceUseProtectedDefault = true });

        var mockTemplateRepo = new Mock<IInvoiceTemplateRepository>();
        mockTemplateRepo.Setup(r => r.GetByIdAsync(7, 5, true)).ReturnsAsync(inactiveTemplate);
        mockTemplateRepo.Setup(r => r.GetByIdAsync(8, 5, true)).ReturnsAsync(activeQuoteTemplate);
        mockTemplateRepo.Setup(r => r.UpdateAsync(It.IsAny<InvoiceTemplate>())).Returns(Task.CompletedTask);

        var service = new InvoiceTemplateService(
            mockTemplateRepo.Object,
            Mock.Of<IInvoiceSnapshotRepository>(),
            Mock.Of<IGeneratedDocumentRepository>(),
            Mock.Of<IInvoiceRepository>(),
            new QuestPdfInvoiceEngine(),
            Mock.Of<IDocumentStorageService>(),
            preferenceRepository: prefStore,
            quotationPdfEngine: new QuestPdfQuotationEngine());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SelectTemplateForDocumentAsync(new SelectDocumentTemplateRequest { DocumentType = "Invoice", TemplateId = 7 }, 5, "Admin"));

        var deleted = await service.DeleteTemplateAsync(8, 5, "Admin");
        Assert.True(deleted);
        var updatedPref = await prefStore.GetByTenantIdAsync(5);
        Assert.Null(updatedPref!.QuotationTemplateId);
    }

    [Fact]
    public async Task Controller_EnforcesRoleAndPermissionAuthorizationForNonAdminUsers()
    {
        var controller = new InvoiceTemplatesController(
            Mock.Of<IInvoiceTemplateService>(),
            Mock.Of<IDocumentStorageService>(),
            Mock.Of<Microsoft.Extensions.Logging.ILogger<InvoiceTemplatesController>>());

        // Viewer role is denied both read and write management endpoints
        var viewer = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("TenantId", "2"), new Claim(ClaimTypes.Role, "Viewer") }, "mock"));
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = viewer } };
        Assert.IsType<ForbidResult>(await controller.GetTemplates(new TemplateFilterRequest(), default));
        Assert.IsType<ForbidResult>(await controller.SelectDocumentTemplate(new SelectDocumentTemplateRequest { DocumentType = "Invoice", TemplateId = 1 }, default));

        // Standard User without settings.manage is denied mutations
        var basicUser = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("TenantId", "2"), new Claim(ClaimTypes.Role, "User") }, "mock"));
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = basicUser } };
        Assert.IsType<ForbidResult>(await controller.CreateTemplate(new CreateTemplateRequest { Name = "Unauthorized" }, default));
        Assert.IsType<ForbidResult>(await controller.DeleteTemplate(1, default));
    }
}

using System.Text;
using System.Text.Json;
using Billing.Application.Interfaces;
using Billing.Application.Services;
using Billing.Contracts.InvoiceTemplate;
using Billing.Domain.Entities;
using Billing.Domain.Enums;
using Billing.Infrastructure.Services;
using Moq;
using Xunit;
using ContractStyle = Billing.Contracts.InvoiceTemplate.TemplateStyle;
using ContractStatus = Billing.Contracts.InvoiceTemplate.TemplateStatus;
using DomainStyle = Billing.Domain.Enums.TemplateStyle;
using DomainStatus = Billing.Domain.Enums.TemplateStatus;

namespace Billing.Tests.Unit;

public class InvoiceTemplateTests
{
    [Fact]
    public async Task CreateTemplate_NewCompany_UsesReferenceLayoutAndColorsWithItsOwnBranding()
    {
        var request = new CreateTemplateRequest
        {
            Name = "Other Company Invoice",
            CompanyDetails = new CompanyDetailsConfigDto { CompanyName = "Other Company Ltd", Email = "billing@other.example" }
        };
        request.Branding.LogoUrl = "data:image/png;base64,other-company-logo";

        var result = await _service.CreateTemplateAsync(request, 2, "Admin");

        var version = Assert.Single(result.Versions);
        Assert.True(version.Layout.UsePirnavStandardLayout);
        Assert.Equal("#6B2E0C", version.Branding.PrimaryColor);
        Assert.Equal("#F7EDE5", version.Branding.SecondaryColor);
        Assert.Equal("right", version.Branding.LogoPosition);
        Assert.Equal("Other Company Ltd", version.CompanyDetails.CompanyName);
        Assert.Equal("billing@other.example", version.CompanyDetails.Email);
        Assert.Equal(request.Branding.LogoUrl, version.Branding.LogoUrl);
        Assert.Equal(request.Terms.TermsAndConditions, version.Terms.TermsAndConditions);
        Assert.Equal(request.Terms.FooterNote, version.Terms.FooterNote);
        Assert.False(result.IsDefault);
        Assert.Equal(ContractStatus.Draft, version.Status);
    }

    [Fact]
    public async Task CreateTemplate_ExplicitLegacyLayout_PreservesRequestedConfiguration()
    {
        var request = new CreateTemplateRequest
        {
            Name = "Custom Legacy Layout",
            Layout = new LayoutConfigDto { UsePirnavStandardLayout = false },
            Branding = new BrandingConfigDto { PrimaryColor = "#123456", SecondaryColor = "#abcdef" },
            Terms = new TermsConfigDto { TermsAndConditions = "Custom terms", FooterNote = "Custom footer" }
        };

        var result = await _service.CreateTemplateAsync(request, 2, "Admin");

        var version = Assert.Single(result.Versions);
        Assert.False(version.Layout.UsePirnavStandardLayout);
        Assert.Equal("#123456", version.Branding.PrimaryColor);
        Assert.Equal("Custom terms", version.Terms.TermsAndConditions);
        Assert.Equal("Custom footer", version.Terms.FooterNote);
    }

    private readonly Mock<IInvoiceTemplateRepository> _mockTemplateRepo;
    private readonly Mock<IInvoiceSnapshotRepository> _mockSnapshotRepo;
    private readonly Mock<IGeneratedDocumentRepository> _mockDocumentRepo;
    private readonly Mock<IInvoiceRepository> _mockInvoiceRepo;
    private readonly Mock<IDocumentStorageService> _mockStorage;
    private readonly IInvoicePdfEngine _pdfEngine;
    private readonly InvoiceTemplateService _service;

    public InvoiceTemplateTests()
    {
        _mockTemplateRepo = new Mock<IInvoiceTemplateRepository>();
        _mockSnapshotRepo = new Mock<IInvoiceSnapshotRepository>();
        _mockDocumentRepo = new Mock<IGeneratedDocumentRepository>();
        _mockInvoiceRepo = new Mock<IInvoiceRepository>();
        _mockStorage = new Mock<IDocumentStorageService>();
        _pdfEngine = new QuestPdfInvoiceEngine();

        _service = new InvoiceTemplateService(
            _mockTemplateRepo.Object,
            _mockSnapshotRepo.Object,
            _mockDocumentRepo.Object,
            _mockInvoiceRepo.Object,
            _pdfEngine,
            _mockStorage.Object);
    }

    [Fact]
    public void QuestPdfEngine_GeneratePreviewPdf_ProducesValidPdfBinary()
    {
        // Arrange
        var request = new TemplatePreviewRequest
        {
            Style = ContractStyle.Standard,
            Branding = new BrandingConfigDto
            {
                PrimaryColor = "#0f2942",
                SecondaryColor = "#0284c7",
                AccentColor = "#f1f5f9"
            },
            CompanyDetails = new CompanyDetailsConfigDto
            {
                CompanyName = "Test Enterprise Technologies",
                Email = "test@enterprise.com",
                AddressLine1 = "123 Business Boulevard",
                City = "Hyderabad",
                State = "Telangana",
                Country = "India"
            },
            Layout = new LayoutConfigDto
            {
                ShowLogo = false,
                ShowHeader = true,
                ShowFooter = true,
                CurrencyCode = "INR",
                CurrencySymbol = "₹"
            }
        };

        // Act
        var pdfBytes = _pdfEngine.GeneratePreviewPdf(request);

        // Assert
        Assert.NotNull(pdfBytes);
        Assert.True(pdfBytes.Length > 1000, "PDF bytes should be non-empty");
        var header = Encoding.ASCII.GetString(pdfBytes.Take(5).ToArray());
        Assert.Equal("%PDF-", header);
    }

    [Fact]
    public void QuestPdfEngine_AllThreeStyles_RenderSuccessfully()
    {
        // Arrange
        var styles = new[] { ContractStyle.Standard, ContractStyle.Professional, ContractStyle.Compact };

        foreach (var style in styles)
        {
            var req = new TemplatePreviewRequest
            {
                Style = style,
                Branding = new BrandingConfigDto { PrimaryColor = "#111827", SecondaryColor = "#374151" },
                CompanyDetails = new CompanyDetailsConfigDto { CompanyName = $"Test for {style}" }
            };

            // Act
            var pdfBytes = _pdfEngine.GeneratePreviewPdf(req);

            // Assert
            Assert.NotNull(pdfBytes);
            Assert.True(pdfBytes.Length > 500);
            var header = Encoding.ASCII.GetString(pdfBytes.Take(5).ToArray());
            Assert.Equal("%PDF-", header);
        }
    }

    [Fact]
    public async Task CreateTemplate_UniqueName_CreatesVersion1Successfully()
    {
        // Arrange
        var request = new CreateTemplateRequest
        {
            Name = "Corporate Template 2026",
            Description = "Corporate invoice template",
            Style = ContractStyle.Standard,
            SetAsDefault = true
        };

        _mockTemplateRepo.Setup(r => r.ExistsByNameAsync("Corporate Template 2026", 1, null))
            .ReturnsAsync(false);
        _mockTemplateRepo.Setup(r => r.AddAsync(It.IsAny<InvoiceTemplate>()))
            .Returns(Task.CompletedTask);
        _mockTemplateRepo.Setup(r => r.UpdateAsync(It.IsAny<InvoiceTemplate>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _service.CreateTemplateAsync(request, 1, "testuser");

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Corporate Template 2026", result.Name);
        Assert.Equal(1, result.CurrentVersionNumber);
        Assert.True(result.IsDefault);
        _mockTemplateRepo.Verify(r => r.AddAsync(It.Is<InvoiceTemplate>(t => t.Name == "Corporate Template 2026")), Times.Once);
    }

    [Fact]
    public async Task CreateTemplate_DuplicateName_ThrowsInvalidOperationException()
    {
        // Arrange
        var request = new CreateTemplateRequest
        {
            Name = "Duplicate Template",
            Style = ContractStyle.Standard
        };

        _mockTemplateRepo.Setup(r => r.ExistsByNameAsync("Duplicate Template", 1, null))
            .ReturnsAsync(true);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.CreateTemplateAsync(request, 1, "testuser"));
    }

    [Fact]
    public async Task UpdateTemplate_WhenActive_BumpsToNewDraftVersion()
    {
        // Arrange
        var existingTemplate = new InvoiceTemplate
        {
            Id = 5,
            TenantId = 1,
            Name = "Active Invoicing",
            Status = DomainStatus.Active,
            CurrentVersionNumber = 1,
            ActiveVersionId = 10,
            Versions = new List<TemplateVersion>
            {
                new()
                {
                    Id = 10,
                    VersionNumber = 1,
                    Status = DomainStatus.Active,
                    BrandingJson = "{}"
                }
            }
        };

        _mockTemplateRepo.Setup(r => r.GetByIdAsync(5, 1, true))
            .ReturnsAsync(existingTemplate);
        _mockTemplateRepo.Setup(r => r.ExistsByNameAsync("Updated Active Invoicing", 1, 5))
            .ReturnsAsync(false);
        _mockTemplateRepo.Setup(r => r.AddVersionAsync(It.IsAny<TemplateVersion>()))
            .Returns(Task.CompletedTask);
        _mockTemplateRepo.Setup(r => r.UpdateAsync(It.IsAny<InvoiceTemplate>()))
            .Returns(Task.CompletedTask);

        var updateReq = new UpdateTemplateRequest
        {
            Name = "Updated Active Invoicing",
            Style = ContractStyle.Professional,
            Branding = new BrandingConfigDto { PrimaryColor = "#ff0000" }
        };

        // Act
        var result = await _service.UpdateTemplateAsync(5, updateReq, 1, "editor");

        // Assert
        Assert.NotNull(result);
        Assert.Equal(1, existingTemplate.CurrentVersionNumber);
        Assert.Equal(1, result.CurrentVersionNumber);
        _mockTemplateRepo.Verify(r => r.AddVersionAsync(It.Is<TemplateVersion>(v => v.VersionNumber == 2 && v.Status == DomainStatus.Draft)), Times.Once);
    }

    [Fact]
    public async Task DuplicateTemplate_ClonesConfigurationIntoDraft()
    {
        // Arrange
        var sourceTemplate = new InvoiceTemplate
        {
            Id = 3,
            TenantId = 1,
            Name = "Base Template",
            Style = DomainStyle.Compact,
            CurrentVersionNumber = 2,
            ActiveVersionId = 20,
            Versions = new List<TemplateVersion>
            {
                new()
                {
                    Id = 20,
                    VersionNumber = 2,
                    Status = DomainStatus.Active,
                    BrandingJson = "{\"PrimaryColor\":\"#123456\"}"
                }
            }
        };

        _mockTemplateRepo.Setup(r => r.GetByIdAsync(3, 1, true))
            .ReturnsAsync(sourceTemplate);
        _mockTemplateRepo.Setup(r => r.ExistsByNameAsync("Cloned Template", 1, null))
            .ReturnsAsync(false);
        _mockTemplateRepo.Setup(r => r.AddAsync(It.IsAny<InvoiceTemplate>()))
            .Returns(Task.CompletedTask);

        var dupReq = new DuplicateTemplateRequest
        {
            NewTemplateName = "Cloned Template",
            NewDescription = "Cloned for client A"
        };

        // Act
        var result = await _service.DuplicateTemplateAsync(3, dupReq, 1, "testuser");

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Cloned Template", result.Name);
        Assert.Equal(ContractStatus.Draft, result.Status);
        Assert.False(result.IsDefault);
        _mockTemplateRepo.Verify(r => r.AddAsync(It.Is<InvoiceTemplate>(t => t.Name == "Cloned Template" && t.Status == DomainStatus.Draft)), Times.Once);
    }

    [Fact]
    public async Task GenerateInvoicePdf_CreatesImmutableSnapshotAndPdfStorage()
    {
        // Arrange
        var invoice = new Invoice
        {
            Id = 101,
            TenantId = 1,
            InvoiceNumber = "INV-2026-0001",
            InvoiceDate = DateTime.UtcNow,
            DueDate = DateTime.UtcNow.AddDays(30),
            Status = "Issued",
            Subtotal = 1000m,
            DiscountAmount = 100m,
            TaxAmount = 162m,
            TotalAmount = 1062m,
            PaidAmount = 0m,
            BalanceAmount = 1062m,
            Customer = new Customer
            {
                Id = 1,
                Name = "Acme Corp",
                CompanyName = "Acme Global Solutions",
                Email = "billing@acme.com",
                Address = "100 Industrial Road",
                Currency = "INR"
            },
            Items = new List<InvoiceItem>
            {
                new()
                {
                    Id = 1,
                    Description = "Cloud Migration Consulting",
                    Quantity = 10,
                    UnitPrice = 100m,
                    DiscountAmount = 10m,
                    TaxAmount = 16.2m,
                    TotalAmount = 106.2m
                }
            }
        };

        var activeTemplate = new InvoiceTemplate
        {
            Id = 1,
            TenantId = 1,
            Name = "Default Corporate",
            Style = DomainStyle.Standard,
            Status = DomainStatus.Active,
            IsDefault = true,
            ActiveVersionId = 2,
            Versions = new List<TemplateVersion>
            {
                new()
                {
                    Id = 1,
                    VersionNumber = 1,
                    Status = DomainStatus.Active,
                    BrandingJson = "{\"PrimaryColor\":\"#0f2942\"}",
                    CompanyDetailsJson = "{\"CompanyName\":\"IBMS Tech\"}",
                    LayoutJson = "{\"ShowHeader\":true,\"ShowFooter\":true}",
                    TermsJson = "{\"TermsAndConditions\":\"Standard Terms\"}"
                },
                new() { Id = 2, VersionNumber = 2, Status = DomainStatus.Draft }
            }
        };

        _mockInvoiceRepo.Setup(r => r.GetByIdAsync(101, 1))
            .ReturnsAsync(invoice);
        _mockDocumentRepo.Setup(r => r.GetByInvoiceIdAsync(101, 1))
            .ReturnsAsync((GeneratedDocument?)null);
        _mockSnapshotRepo.Setup(r => r.GetByInvoiceIdAsync(101, 1))
            .ReturnsAsync((InvoiceSnapshot?)null);
        _mockTemplateRepo.Setup(r => r.GetDefaultTemplateAsync(1))
            .ReturnsAsync(activeTemplate);
        _mockStorage.Setup(s => s.SaveDocumentAsync(It.IsAny<byte[]>(), It.IsAny<string>(), "application/pdf", 1, default))
            .ReturnsAsync("tenant_1/INV-2026-0001.pdf");
        _mockSnapshotRepo.Setup(r => r.AddAsync(It.IsAny<InvoiceSnapshot>()))
            .Returns(Task.CompletedTask);
        _mockDocumentRepo.Setup(r => r.AddAsync(It.IsAny<GeneratedDocument>()))
            .Returns(Task.CompletedTask);

        var req = new GenerateInvoicePdfRequest
        {
            InvoiceId = 101,
            ForceRegenerate = false
        };

        // Act
        var response = await _service.GenerateInvoicePdfAsync(req, 1, "generatorUser");

        // Assert
        Assert.NotNull(response);
        Assert.Equal("INV-2026-0001", response.InvoiceNumber);
        Assert.Equal("INV-2026-0001.pdf", response.FileName);
        Assert.False(response.IsHistoricalReproduction);
        _mockSnapshotRepo.Verify(r => r.AddAsync(It.Is<InvoiceSnapshot>(s => s.InvoiceId == 101 && s.TemplateVersionId == 1)), Times.Once);
        _mockStorage.Verify(s => s.SaveDocumentAsync(It.IsAny<byte[]>(), "INV-2026-0001.pdf", "application/pdf", 1, default), Times.Once);
    }

    [Fact]
    public async Task SetDefaultTemplate_ValidTemplate_SetsAsActiveDefaultAndLogsAudit()
    {
        // Arrange
        var template = new InvoiceTemplate
        {
            Id = 8,
            TenantId = 1,
            Name = "TrailTemplate",
            Status = DomainStatus.Draft,
            IsDefault = false,
            CurrentVersionNumber = 2,
            Versions = new List<TemplateVersion>
            {
                new()
                {
                    Id = 81,
                    TemplateId = 8,
                    VersionNumber = 1,
                    Status = DomainStatus.Draft
                },
                new()
                {
                    Id = 82,
                    TemplateId = 8,
                    VersionNumber = 2,
                    Status = DomainStatus.Draft
                }
            }
        };

        _mockTemplateRepo.Setup(r => r.GetByIdAsync(8, 1, true))
            .ReturnsAsync(template);
        _mockTemplateRepo.Setup(r => r.ClearDefaultTemplateAsync(1, 8, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _mockTemplateRepo.Setup(r => r.UpdateVersionAsync(It.IsAny<TemplateVersion>()))
            .Returns(Task.CompletedTask);
        _mockTemplateRepo.Setup(r => r.UpdateAsync(It.IsAny<InvoiceTemplate>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _service.SetDefaultTemplateAsync(8, 1, "Acme Admin");

        // Assert
        Assert.NotNull(result);
        Assert.True(result.IsDefault);
        Assert.Equal(ContractStatus.Active, result.Status);
        Assert.Equal(82, template.ActiveVersionId);
        var v2 = template.Versions.First(v => v.VersionNumber == 2);
        Assert.Equal(DomainStatus.Active, v2.Status);

        _mockTemplateRepo.Verify(r => r.ClearDefaultTemplateAsync(1, 8, It.IsAny<CancellationToken>()), Times.Once);
        _mockTemplateRepo.Verify(r => r.UpdateVersionAsync(It.Is<TemplateVersion>(v => v.Id == 82 && v.Status == DomainStatus.Active)), Times.Once);
        _mockTemplateRepo.Verify(r => r.UpdateAsync(It.Is<InvoiceTemplate>(t => t.Id == 8 && t.IsDefault && t.Status == DomainStatus.Active)), Times.Once);
    }

    [Fact]
    public async Task SetDefaultTemplate_NonExistentTemplate_ThrowsKeyNotFoundException()
    {
        // Arrange
        _mockTemplateRepo.Setup(r => r.GetByIdAsync(999, 1, true))
            .ReturnsAsync((InvoiceTemplate?)null);

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.SetDefaultTemplateAsync(999, 1, "Acme Admin"));
    }

    private InvoiceTemplate PublishedTemplateWithDraft(int? pointer = 90)
    {
        var template = new InvoiceTemplate
        {
            Id = 5, TenantId = 1, Name = "Published", Status = DomainStatus.Active,
            IsDefault = true, CurrentVersionNumber = 10, ActiveVersionId = pointer,
            Versions = new List<TemplateVersion>
            {
                new() { Id = 90, VersionNumber = 9, Status = DomainStatus.Active },
                new() { Id = 100, VersionNumber = 10, Status = DomainStatus.Draft }
            }
        };
        _mockTemplateRepo.Setup(r => r.GetByIdAsync(5, 1, true)).ReturnsAsync(template);
        _mockTemplateRepo.Setup(r => r.GetPagedListAsync(1, null, null, null, 1, 10))
            .ReturnsAsync((new List<InvoiceTemplate> { template }, 1));
        return template;
    }

    [Theory]
    [InlineData(90)]
    [InlineData(100)]
    [InlineData(null)]
    public async Task ListAndHistory_ResolvePublishedVersionWithoutChangingLegacyRecords(int? pointer)
    {
        var template = PublishedTemplateWithDraft(pointer);
        var list = await _service.GetTemplatesAsync(new TemplateFilterRequest { PageNumber = 1, PageSize = 10 }, 1);
        var detail = await _service.GetTemplateByIdAsync(5, 1);
        var history = await _service.GetTemplateVersionsAsync(5, 1);
        Assert.Equal(9, list.Items.Single().CurrentVersionNumber);
        Assert.Equal(9, detail.ActiveVersion!.VersionNumber);
        Assert.Equal(ContractStatus.Active, detail.Status);
        Assert.True(detail.IsDefault);
        Assert.True(history.Single(v => v.VersionNumber == 9).IsCurrent);
        Assert.False(history.Single(v => v.VersionNumber == 10).IsCurrent);
        Assert.Equal(ContractStatus.Draft, history.Single(v => v.VersionNumber == 10).Status);
        Assert.Equal(pointer, template.ActiveVersionId);
        Assert.Equal(10, template.CurrentVersionNumber);
    }

    [Fact]
    public async Task PublishThenCreateDraft_KeepsPublishedVersionCurrentAndPreservesHistory()
    {
        var template = PublishedTemplateWithDraft();
        var activated = await _service.ActivateTemplateAsync(5, 10, 1, "editor");
        Assert.Equal(10, activated.CurrentVersionNumber);
        Assert.Equal(100, activated.ActiveVersionId);
        Assert.False(activated.Versions.Single(v => v.VersionNumber == 9).IsCurrent);
        var updated = await _service.UpdateTemplateAsync(5, new UpdateTemplateRequest { Name = "Published" }, 1, "editor");
        Assert.Equal(10, updated.CurrentVersionNumber);
        Assert.Equal(10, template.CurrentVersionNumber);
        Assert.Equal(3, updated.Versions.Count);
        Assert.True(updated.Versions.Single(v => v.VersionNumber == 10).IsCurrent);
        Assert.Equal(ContractStatus.Draft, updated.Versions.Single(v => v.VersionNumber == 11).Status);
        Assert.False(updated.Versions.Single(v => v.VersionNumber == 11).IsCurrent);
    }

    [Fact]
    public async Task SetDefault_WithPublishedVersion_DoesNotPublishNewerDraft()
    {
        var template = PublishedTemplateWithDraft();
        var result = await _service.SetDefaultTemplateAsync(5, 1, "editor");
        Assert.True(result.IsDefault);
        Assert.Equal(9, result.CurrentVersionNumber);
        Assert.Equal(DomainStatus.Draft, template.Versions.Single(v => v.VersionNumber == 10).Status);
    }

    [Fact]
    public async Task CreateDraft_WithExistingDraft_UsesNextHistoryNumberAndKeepsActiveVersion()
    {
        var template = PublishedTemplateWithDraft();
        var result = await _service.UpdateTemplateAsync(5, new UpdateTemplateRequest { Name = "Published" }, 1, "editor");
        Assert.Equal(9, result.CurrentVersionNumber);
        Assert.Equal(90, result.ActiveVersionId);
        Assert.Equal(ContractStatus.Draft, result.Versions.Single(v => v.VersionNumber == 11).Status);
        Assert.Equal(DomainStatus.Draft, template.Versions.Single(v => v.VersionNumber == 10).Status);
    }

    [Fact]
    public async Task PublishedPointer_TakesPrecedenceOverHigherHistoricalActiveVersion()
    {
        var template = PublishedTemplateWithDraft();
        template.Versions.Single(v => v.VersionNumber == 10).Status = DomainStatus.Active;
        var result = await _service.GetTemplateByIdAsync(5, 1);
        Assert.Equal(9, result.CurrentVersionNumber);
        Assert.Single(result.Versions.Where(v => v.IsCurrent));
        template.Versions.Remove(template.Versions.Single(v => v.VersionNumber == 10));
        Assert.Equal(9, (await _service.GetTemplateByIdAsync(5, 1)).CurrentVersionNumber);
    }

    [Fact]
    public void DebugPirnavPreviewPdfException()
    {
        var request = new TemplatePreviewRequest
        {
            Style = ContractStyle.Professional,
            Branding = new BrandingConfigDto
            {
                LogoUrl = "/template-assets/pirnav.png",
                LogoName = "pirnav.png",
                LogoPosition = "right",
                LogoWidth = 132,
                PrimaryColor = "#70472f",
                SecondaryColor = "#a46a43",
                AccentColor = "#f1e6dc",
                FontFamily = "Segoe UI"
            },
            CompanyDetails = new CompanyDetailsConfigDto
            {
                CompanyName = "Pirnav Software Solutions Pvt. Ltd.",
                AddressLine1 = "",
                Country = "India"
            },
            Layout = new LayoutConfigDto
            {
                UsePirnavStandardLayout = true,
                ShowLogo = true,
                ShowHeader = true,
                ShowFooter = true,
                ShowTaxBreakdown = true,
                ShowPaymentInstructions = true,
                ShowTermsAndConditions = true,
                CurrencyCode = "INR",
                CurrencySymbol = "₹",
                MarginTopMm = 12,
                MarginBottomMm = 12,
                MarginLeftMm = 14,
                MarginRightMm = 14
            },
            PaymentInstructions = new PaymentInstructionsConfigDto(),
            Terms = new TermsConfigDto
            {
                TermsAndConditions = "1. Payment terms.",
                FooterNote = "Thank you for choosing us! This is a system-generated invoice and does not require a physical signature."
            },
            CustomSampleData = new InvoiceSnapshotDto
            {
                InvoiceId = 49,
                InvoiceNumber = "INV-2026-10-000100",
                IssueDate = new DateTime(2026, 10, 7),
                DueDate = new DateTime(2026, 11, 7),
                Status = "Paid",
                Currency = "INR",
                CurrencySymbol = "₹",
                Customer = new CustomerSnapshotDto
                {
                    CustomerId = 31,
                    CustomerName = "Pratap",
                    CustomerCode = "CUST-027",
                    BillingAddress = "HITECH COLONY"
                },
                Items = new List<InvoiceItemSnapshotDto>
                {
                    new()
                    {
                        ItemId = 53,
                        ItemName = "sun Flower oil",
                        Description = "sun Flower oil",
                        Quantity = 1,
                        Unit = "Box",
                        UnitPrice = 5400,
                        DiscountAmount = 648,
                        TaxRatePercent = 22,
                        TaxAmount = 1045.44m,
                        LineTotal = 5797.44m
                    }
                },
                Subtotal = 5400,
                TotalDiscount = 648,
                TotalTax = 1045.44m,
                TotalAdditionalCharges = 0,
                GrandTotal = 5797,
                AmountPaid = 5797,
                BalanceDue = 0
            }
        };

        var bytes = _pdfEngine.GeneratePreviewPdf(request);
        Assert.NotNull(bytes);
        Assert.NotEmpty(bytes);
    }

    [Fact]
    public void QuestPdfEngine_IncludePayOnlineLinkToggle_ControlsPayOnlineUriInGeneratedPdf()
    {
        var template = new TemplateVersionDto
        {
            Branding = new BrandingConfigDto { PrimaryColor = "#6B2E0C", SecondaryColor = "#F7EDE5" },
            CompanyDetails = new CompanyDetailsConfigDto { CompanyName = "Pirnav Software Solutions Pvt. Ltd.", Country = "India" },
            Layout = new LayoutConfigDto
            {
                UsePirnavStandardLayout = false,
                ShowHeader = true,
                ShowFooter = true,
                ShowPaymentInstructions = true,
                ShowTermsAndConditions = true,
                CurrencyCode = "INR",
                CurrencySymbol = "₹",
                MarginTopMm = 12,
                MarginBottomMm = 12,
                MarginLeftMm = 14,
                MarginRightMm = 14
            },
            PaymentInstructions = new PaymentInstructionsConfigDto { BankName = "HDFC Bank", AccountNumber = "123456", UpiId = "pirnav@upi" },
            Terms = new TermsConfigDto { TermsAndConditions = "Pay in 30 days.", FooterNote = "Generated invoice" }
        };

        InvoiceSnapshotDto CreateSnapshot(bool includePayOnlineLink) => new()
        {
            InvoiceId = 49,
            TenantId = 2,
            InvoiceNumber = "INV-2026-11-000049",
            IssueDate = new DateTime(2026, 11, 10),
            DueDate = new DateTime(2026, 12, 10),
            Status = "Issued",
            Currency = "INR",
            CurrencySymbol = "₹",
            IncludePayOnlineLink = includePayOnlineLink,
            Customer = new CustomerSnapshotDto { CustomerId = 31, CustomerName = "Pratap", CustomerCode = "CUST-027", BillingAddress = "Hyderabad" },
            Items = new List<InvoiceItemSnapshotDto>
            {
                new() { ItemId = 1, ItemName = "Service", Description = "Service", Quantity = 1, Unit = "Job", UnitPrice = 1000, TaxRatePercent = 18, TaxAmount = 180, LineTotal = 1180 }
            },
            Subtotal = 1000,
            TotalTax = 180,
            GrandTotal = 1180,
            AmountPaid = 0,
            BalanceDue = 1180
        };

        var pdfWithLink = Encoding.Latin1.GetString(_pdfEngine.GenerateInvoicePdf(CreateSnapshot(true), template));
        var pdfWithoutLink = Encoding.Latin1.GetString(_pdfEngine.GenerateInvoicePdf(CreateSnapshot(false), template));

        Assert.Contains("/pay/49?tenantId=2", pdfWithLink);
        Assert.DoesNotContain("/pay/49?tenantId=2", pdfWithoutLink);
    }

    [Fact]
    public async Task GenerateInvoicePdf_PirnavStandardV2_ComputesDynamicCgstSgstAndFullBillingAddressAndOmitsPayOnlineUri()
    {
        var mockTaxRepo = new Mock<ITaxRepository>();
        mockTaxRepo.Setup(t => t.GetSettingsAsync(1))
            .ReturnsAsync(new TaxSetting { TenantId = 1, State = "Telangana", IsTaxEnabled = true });

        var service = new InvoiceTemplateService(
            _mockTemplateRepo.Object,
            _mockSnapshotRepo.Object,
            _mockDocumentRepo.Object,
            _mockInvoiceRepo.Object,
            _pdfEngine,
            _mockStorage.Object,
            taxRepository: mockTaxRepo.Object);

        var invoice = new Invoice
        {
            Id = 47,
            TenantId = 1,
            InvoiceNumber = "INV-2026-11-000047",
            InvoiceDate = new DateTime(2026, 11, 10),
            DueDate = new DateTime(2026, 12, 10),
            Status = "Issued",
            Currency = "INR",
            Reference = "QT-2026-11-0009",
            Notes = "Delivered via courier.",
            TermsAndConditions = "1. Pay on receipt.",
            Subtotal = 4999m,
            DiscountAmount = 0m,
            TaxAmount = 599.88m,
            TotalAmount = 5598.88m,
            PaidAmount = 0m,
            BalanceAmount = 5598.88m,
            Customer = new Customer
            {
                Id = 6,
                CustomerCode = "CUST-006",
                Name = "sanya solutions",
                Email = "mukkalla0607@gmail.com",
                Address = "hitechcity",
                City = "Hyderabad",
                State = "Telangana",
                PostalCode = "500081",
                Country = "India"
            },
            Items = new List<InvoiceItem>
            {
                new()
                {
                    Id = 1,
                    Description = "noise smart watch",
                    Quantity = 1,
                    UnitPrice = 4999m,
                    DiscountAmount = 0m,
                    TaxRate = 12m,
                    TaxAmount = 599.88m,
                    TotalAmount = 5598.88m,
                    HSNSAC = "8517"
                }
            }
        };

        var pirnavTemplate = new InvoiceTemplate
        {
            Id = 2,
            TenantId = 1,
            Name = "Pirnav Standard Invoice",
            Style = DomainStyle.Standard,
            Status = DomainStatus.Active,
            IsDefault = true,
            ActiveVersionId = 20,
            Versions = new List<TemplateVersion>
            {
                new()
                {
                    Id = 20,
                    VersionNumber = 1,
                    Status = DomainStatus.Active,
                    BrandingJson = "{\"PrimaryColor\":\"#6B2E0C\",\"SecondaryColor\":\"#F7EDE5\",\"LogoUrl\":\"/template-assets/pirnav.png\",\"LogoPosition\":\"right\"}",
                    CompanyDetailsJson = "{\"CompanyName\":\"Pirnav Software Solutions Pvt. Ltd.\",\"Email\":\"pradeep@pirnav.com\",\"Phone\":\"+91 8121076485\",\"AddressLine1\":\"Capital Park Road, Cyber Hills Colony\",\"City\":\"Hyderabad\",\"State\":\"Telangana\",\"PostalCode\":\"500081\"}",
                    LayoutJson = "{\"UsePirnavStandardLayout\":true,\"ShowLogo\":true,\"ShowHeader\":true,\"ShowFooter\":true,\"ShowTermsAndConditions\":true,\"CurrencyCode\":\"INR\",\"CurrencySymbol\":\"₹\"}",
                    PaymentInstructionsJson = "{}",
                    TermsJson = "{\"TermsAndConditions\":\"Default terms\",\"FooterNote\":\"Thank you for choosing us! This is a system-generated invoice and does not require a physical signature.\"}"
                }
            }
        };

        InvoiceSnapshot? capturedSnapshot = null;
        byte[]? capturedPdfBytes = null;

        _mockInvoiceRepo.Setup(r => r.GetByIdAsync(47, 1)).ReturnsAsync(invoice);
        _mockDocumentRepo.Setup(r => r.GetByInvoiceIdAsync(47, 1)).ReturnsAsync((GeneratedDocument?)null);
        _mockSnapshotRepo.Setup(r => r.GetByInvoiceIdAsync(47, 1)).ReturnsAsync((InvoiceSnapshot?)null);
        _mockTemplateRepo.Setup(r => r.GetDefaultTemplateAsync(1)).ReturnsAsync(pirnavTemplate);
        _mockSnapshotRepo.Setup(r => r.AddAsync(It.IsAny<InvoiceSnapshot>()))
            .Callback<InvoiceSnapshot>(s => capturedSnapshot = s)
            .Returns(Task.CompletedTask);
        _mockStorage.Setup(s => s.SaveDocumentAsync(It.IsAny<byte[]>(), It.IsAny<string>(), "application/pdf", 1, default))
            .Callback<byte[], string, string, int, CancellationToken>((b, _, _, _, _) => capturedPdfBytes = b)
            .ReturnsAsync("tenant_1/INV-2026-11-000047.pdf");
        _mockDocumentRepo.Setup(r => r.AddAsync(It.IsAny<GeneratedDocument>())).Returns(Task.CompletedTask);

        var response = await service.GenerateInvoicePdfAsync(new GenerateInvoicePdfRequest { InvoiceId = 47, ForceRegenerate = true, IncludePayOnlineLink = true }, 1, "Admin");

        Assert.Equal("INV-2026-11-000047.pdf", response.FileName);
        Assert.NotNull(capturedSnapshot);
        Assert.NotNull(capturedPdfBytes);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(capturedPdfBytes, 0, 5));
        // Option B: Pirnav Standard PDF omits Pay Online link inside PDF even when IncludePayOnlineLink is true for email.
        Assert.DoesNotContain("/pay/47", Encoding.Latin1.GetString(capturedPdfBytes));

        var snapshotDto = JsonSerializer.Deserialize<InvoiceSnapshotDto>(capturedSnapshot!.SnapshotDataJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal("hitechcity, Hyderabad, Telangana, 500081, India", snapshotDto.Customer.BillingAddress);
        Assert.Equal("QT-2026-11-0009", snapshotDto.Reference);
        Assert.Equal("Delivered via courier.", snapshotDto.Notes);
        Assert.Equal("1. Pay on receipt.", snapshotDto.TermsAndConditions);
        Assert.Equal(5598.88m, snapshotDto.GrandTotal);
        Assert.Equal(2, snapshotDto.TaxBreakdowns.Count);
        Assert.Contains(snapshotDto.TaxBreakdowns, t => t.TaxName == "CGST" && t.RatePercent == 6m && t.TaxAmount == 299.94m);
        Assert.Contains(snapshotDto.TaxBreakdowns, t => t.TaxName == "SGST" && t.RatePercent == 6m && t.TaxAmount == 299.94m);
    }

    [Fact]
    public async Task GenerateInvoicePdf_InterStateCustomer_ComputesIgstAndForceRegenerateRefreshesQuotationFields()
    {
        var mockTaxRepo = new Mock<ITaxRepository>();
        mockTaxRepo.Setup(t => t.GetSettingsAsync(1))
            .ReturnsAsync(new TaxSetting { TenantId = 1, State = "Telangana", IsTaxEnabled = true });

        var mockQuotationRepo = new Mock<IQuotationRepository>();
        mockQuotationRepo.Setup(q => q.GetByIdAsync(90, 1))
            .ReturnsAsync(new Quotation { Id = 90, QuoteNumber = "QT-2026-90", Notes = "Quotation special note", TermsAndConditions = "Quotation net 15" });

        var service = new InvoiceTemplateService(
            _mockTemplateRepo.Object,
            _mockSnapshotRepo.Object,
            _mockDocumentRepo.Object,
            _mockInvoiceRepo.Object,
            _pdfEngine,
            _mockStorage.Object,
            taxRepository: mockTaxRepo.Object,
            quotationRepository: mockQuotationRepo.Object);

        var invoice = new Invoice
        {
            Id = 88,
            TenantId = 1,
            QuotationId = 90,
            InvoiceNumber = "INV-2026-11-000088",
            InvoiceDate = new DateTime(2026, 11, 11),
            Status = "Issued",
            Currency = "INR",
            Subtotal = 2000m,
            DiscountAmount = 200m,
            TaxAmount = 324m,
            TotalAmount = 2124m,
            BalanceAmount = 2124m,
            Customer = new Customer { Id = 8, Name = "Bengaluru Buyer", State = "Karnataka", Email = "buyer@ka.example" },
            Items = new List<InvoiceItem>
            {
                new() { Id = 1, Description = "Cloud Plan", Quantity = 2, UnitPrice = 1000m, DiscountAmount = 200m, TaxRate = 18m, TaxAmount = 324m, TotalAmount = 2124m }
            }
        };

        var existingSnapshot = new InvoiceSnapshot
        {
            Id = 5,
            TenantId = 1,
            InvoiceId = 88,
            InvoiceNumber = "INV-2026-11-000088",
            SnapshotDataJson = "{\"InvoiceId\":88,\"TaxBreakdowns\":[{\"TaxName\":\"GST\",\"RatePercent\":18,\"TaxAmount\":100}]}",
            TemplateConfigJson = "{\"VersionNumber\":1,\"Layout\":{\"UsePirnavStandardLayout\":true}}"
        };

        _mockInvoiceRepo.Setup(r => r.GetByIdAsync(88, 1)).ReturnsAsync(invoice);
        _mockDocumentRepo.Setup(r => r.GetByInvoiceIdAsync(88, 1)).ReturnsAsync((GeneratedDocument?)null);
        _mockSnapshotRepo.Setup(r => r.GetByInvoiceIdAsync(88, 1)).ReturnsAsync(existingSnapshot);
        _mockStorage.Setup(s => s.SaveDocumentAsync(It.IsAny<byte[]>(), It.IsAny<string>(), "application/pdf", 1, default))
            .ReturnsAsync("tenant_1/INV-2026-11-000088.pdf");
        _mockDocumentRepo.Setup(r => r.AddAsync(It.IsAny<GeneratedDocument>())).Returns(Task.CompletedTask);
        _mockSnapshotRepo.Setup(r => r.UpdateAsync(existingSnapshot)).Returns(Task.CompletedTask);

        await service.GenerateInvoicePdfAsync(new GenerateInvoicePdfRequest { InvoiceId = 88, ForceRegenerate = true }, 1, "Admin");

        var refreshed = JsonSerializer.Deserialize<InvoiceSnapshotDto>(existingSnapshot.SnapshotDataJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.True(refreshed.IsInterState);
        Assert.Equal("QT-2026-90", refreshed.Reference);
        Assert.Equal("Quotation special note", refreshed.Notes);
        Assert.Equal("Quotation net 15", refreshed.TermsAndConditions);
        var igst = Assert.Single(refreshed.TaxBreakdowns);
        Assert.Equal("IGST", igst.TaxName);
        Assert.Equal(18m, igst.RatePercent);
        Assert.Equal(324m, igst.TaxAmount);
    }

    [Fact]
    public async Task UpdateCompanyBrandingAsync_UpdatesSidebarAndPortalLogos_WithoutModifyingInvoiceLogo()
    {
        var template = new InvoiceTemplate
        {
            Id = 5,
            TenantId = 2,
            Name = "Pirnav Standard Invoice",
            Style = DomainStyle.Standard,
            Status = DomainStatus.Active,
            IsDefault = true,
            CurrentVersionNumber = 1,
            ActiveVersionId = 50,
            Versions = new List<TemplateVersion>
            {
                new()
                {
                    Id = 50,
                    TemplateId = 5,
                    TenantId = 2,
                    VersionNumber = 1,
                    Status = DomainStatus.Active,
                    BrandingJson = "{\"LogoUrl\":\"/template-assets/pirnav.png\",\"LogoName\":\"pirnav.png\",\"LogoPosition\":\"right\",\"LogoWidth\":132}",
                    CompanyDetailsJson = "{}",
                    LayoutJson = "{}",
                    PaymentInstructionsJson = "{}",
                    TermsJson = "{}"
                }
            }
        };

        _mockTemplateRepo.Setup(r => r.GetDefaultTemplateAsync(2)).ReturnsAsync(template);
        _mockTemplateRepo.Setup(r => r.GetPagedListAsync(2, null, null, null, 1, 10))
            .ReturnsAsync((new List<InvoiceTemplate> { template }, 1));
        _mockTemplateRepo.Setup(r => r.GetByIdAsync(5, 2, true)).ReturnsAsync(template);
        _mockTemplateRepo.Setup(r => r.ExistsByNameAsync(It.IsAny<string>(), 2, 5)).ReturnsAsync(false);
        _mockTemplateRepo.Setup(r => r.AddVersionAsync(It.IsAny<TemplateVersion>()))
            .Callback<TemplateVersion>(v => { v.Id = 51; })
            .Returns(Task.CompletedTask);
        _mockTemplateRepo.Setup(r => r.UpdateAsync(template)).Returns(Task.CompletedTask);

        var service = new InvoiceTemplateService(
            _mockTemplateRepo.Object,
            _mockSnapshotRepo.Object,
            _mockDocumentRepo.Object,
            _mockInvoiceRepo.Object,
            _pdfEngine,
            _mockStorage.Object);

        var updated = await service.UpdateCompanyBrandingAsync(new UpdateCompanyBrandingRequest
        {
            Branding = new BrandingConfigDto
            {
                SidebarLogoUrl = "data:image/png;base64,c2lkZWJhcg==",
                SidebarLogoName = "sidebar-custom.png",
                PortalLogoUrl = "data:image/png;base64,cG9ydGFs",
                PortalLogoName = "portal-custom.png",
                AppBrandName = "ACME",
                AppBrandSubtitle = "ACME BILLING SUITE"
            }
        }, tenantId: 2, user: "AcmeAdmin");

        Assert.Equal("/template-assets/pirnav.png", updated.Branding.LogoUrl);
        Assert.Equal("pirnav.png", updated.Branding.LogoName);
        Assert.Equal("right", updated.Branding.LogoPosition);
        Assert.Equal(132, updated.Branding.LogoWidth);
        Assert.Equal("data:image/png;base64,c2lkZWJhcg==", updated.Branding.SidebarLogoUrl);
        Assert.Equal("data:image/png;base64,cG9ydGFs", updated.Branding.PortalLogoUrl);
        Assert.Equal("ACME", updated.Branding.AppBrandName);
        Assert.Equal("ACME BILLING SUITE", updated.Branding.AppBrandSubtitle);

        var publicBranding = await service.GetPublicAppBrandingAsync(2);
        Assert.Equal("data:image/png;base64,c2lkZWJhcg==", publicBranding.SidebarLogoUrl);
        Assert.Equal("data:image/png;base64,cG9ydGFs", publicBranding.PortalLogoUrl);
        Assert.Equal("ACME", publicBranding.AppBrandName);
        Assert.Equal("ACME BILLING SUITE", publicBranding.AppBrandSubtitle);
    }

    [Fact]
    public async Task UpdateCompanyBrandingAsync_ResetsSidebarPortalAndBrandName_WithoutTriggeringMobileValidation_WhenCompanyPhoneHasSpaces()
    {
        var template = new InvoiceTemplate
        {
            Id = 6,
            TenantId = 3,
            Name = "Pirnav Standard Invoice",
            Style = DomainStyle.Professional,
            Status = DomainStatus.Active,
            IsDefault = true,
            CurrentVersionNumber = 1,
            ActiveVersionId = 60,
            Versions = new List<TemplateVersion>
            {
                new()
                {
                    Id = 60,
                    TemplateId = 6,
                    TenantId = 3,
                    VersionNumber = 1,
                    Status = DomainStatus.Active,
                    BrandingJson = "{\"LogoUrl\":\"/template-assets/pirnav.png\",\"LogoName\":\"pirnav.png\",\"SidebarLogoUrl\":\"data:image/png;base64,c2lkZWJhcg==\",\"SidebarLogoName\":\"pirnav.png\",\"PortalLogoUrl\":\"data:image/png;base64,cG9ydGFs\",\"PortalLogoName\":\"portal.png\",\"AppBrandName\":\"IBMSMS\",\"AppBrandSubtitle\":\"INVOICE BILLING MANAGEMENT SYSTEM\"}",
                    CompanyDetailsJson = "{\"CompanyName\":\"Pirnav Software Solutions Pvt. Ltd.\",\"Email\":\"info@pirnav.com\",\"Phone\":\"+91 8121076485\",\"Country\":\"India\"}",
                    LayoutJson = "{\"UsePirnavStandardLayout\":true,\"ShowLogo\":true}",
                    PaymentInstructionsJson = "{}",
                    TermsJson = "{}"
                }
            }
        };

        _mockTemplateRepo.Setup(r => r.GetDefaultTemplateAsync(3)).ReturnsAsync(template);
        _mockTemplateRepo.Setup(r => r.GetPagedListAsync(3, null, null, null, 1, 10))
            .ReturnsAsync((new List<InvoiceTemplate> { template }, 1));
        _mockTemplateRepo.Setup(r => r.GetByIdAsync(6, 3, true)).ReturnsAsync(template);
        _mockTemplateRepo.Setup(r => r.ExistsByNameAsync(It.IsAny<string>(), 3, 6)).ReturnsAsync(false);
        var nextVersionId = 61;
        _mockTemplateRepo.Setup(r => r.AddVersionAsync(It.IsAny<TemplateVersion>()))
            .Callback<TemplateVersion>(v => { v.Id = nextVersionId++; })
            .Returns(Task.CompletedTask);
        _mockTemplateRepo.Setup(r => r.UpdateVersionAsync(It.IsAny<TemplateVersion>())).Returns(Task.CompletedTask);
        _mockTemplateRepo.Setup(r => r.UpdateAsync(template)).Returns(Task.CompletedTask);

        var service = new InvoiceTemplateService(
            _mockTemplateRepo.Object,
            _mockSnapshotRepo.Object,
            _mockDocumentRepo.Object,
            _mockInvoiceRepo.Object,
            _pdfEngine,
            _mockStorage.Object);

        // 1. Reset Sidebar & Navigation Logo only
        var afterSidebarReset = await service.UpdateCompanyBrandingAsync(new UpdateCompanyBrandingRequest
        {
            Branding = new BrandingConfigDto
            {
                SidebarLogoUrl = string.Empty,
                SidebarLogoName = string.Empty
            }
        }, tenantId: 3, user: "AcmeAdmin");

        Assert.Equal(string.Empty, afterSidebarReset.Branding.SidebarLogoUrl);
        Assert.Equal(string.Empty, afterSidebarReset.Branding.SidebarLogoName);
        Assert.Equal("data:image/png;base64,cG9ydGFs", afterSidebarReset.Branding.PortalLogoUrl);
        Assert.Equal("IBMSMS", afterSidebarReset.Branding.AppBrandName);
        Assert.Equal("+91 8121076485", afterSidebarReset.CompanyDetails.Phone);
        Assert.Equal("/template-assets/pirnav.png", afterSidebarReset.Branding.LogoUrl);

        // Reload check returns persisted empty sidebar logo
        var reloaded = await service.GetCompanyBrandingAsync(3);
        Assert.Equal(string.Empty, reloaded.Branding.SidebarLogoUrl);
        Assert.Equal(string.Empty, reloaded.Branding.SidebarLogoName);

        // 2. Reset Portal Logo only
        var afterPortalReset = await service.UpdateCompanyBrandingAsync(new UpdateCompanyBrandingRequest
        {
            Branding = new BrandingConfigDto
            {
                PortalLogoUrl = string.Empty,
                PortalLogoName = string.Empty
            }
        }, tenantId: 3, user: "AcmeAdmin");
        Assert.Equal(string.Empty, afterPortalReset.Branding.PortalLogoUrl);
        Assert.Equal("IBMSMS", afterPortalReset.Branding.AppBrandName);

        // 3. Reset Application & Sidebar Brand Name only
        var afterBrandReset = await service.UpdateCompanyBrandingAsync(new UpdateCompanyBrandingRequest
        {
            Branding = new BrandingConfigDto
            {
                AppBrandName = string.Empty,
                AppBrandSubtitle = string.Empty
            }
        }, tenantId: 3, user: "AcmeAdmin");
        Assert.Equal(string.Empty, afterBrandReset.Branding.AppBrandName);
        Assert.Equal(string.Empty, afterBrandReset.Branding.AppBrandSubtitle);
        Assert.Equal("+91 8121076485", afterBrandReset.CompanyDetails.Phone);
    }

    [Fact]
    public async Task UpdateCompanyBrandingAsync_StillValidatesMobileNumber_WhenCompanyDetailsAreSubmitted()
    {
        var template = new InvoiceTemplate
        {
            Id = 7,
            TenantId = 4,
            Name = "Pirnav Standard Invoice",
            Style = DomainStyle.Professional,
            Status = DomainStatus.Active,
            IsDefault = true,
            CurrentVersionNumber = 1,
            ActiveVersionId = 70,
            Versions = new List<TemplateVersion>
            {
                new()
                {
                    Id = 70,
                    TemplateId = 7,
                    TenantId = 4,
                    VersionNumber = 1,
                    Status = DomainStatus.Active,
                    BrandingJson = "{}",
                    CompanyDetailsJson = "{\"CompanyName\":\"Acme\",\"Phone\":\"9876543210\"}",
                    LayoutJson = "{}",
                    PaymentInstructionsJson = "{}",
                    TermsJson = "{}"
                }
            }
        };

        _mockTemplateRepo.Setup(r => r.GetDefaultTemplateAsync(4)).ReturnsAsync(template);

        var service = new InvoiceTemplateService(
            _mockTemplateRepo.Object,
            _mockSnapshotRepo.Object,
            _mockDocumentRepo.Object,
            _mockInvoiceRepo.Object,
            _pdfEngine,
            _mockStorage.Object);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateCompanyBrandingAsync(new UpdateCompanyBrandingRequest
        {
            CompanyDetails = new CompanyDetailsConfigDto
            {
                CompanyName = "Acme",
                Phone = "12345"
            }
        }, tenantId: 4, user: "AcmeAdmin"));

        Assert.Equal("Enter a valid 10-digit Indian mobile number without spaces, optionally prefixed with +91.", ex.Message);
    }

    [Fact]
    public async Task DraftInvoicePdf_RegeneratesWithNewSelectedTemplate_WhenPreferenceChangesBeforeIssuance()
    {
        var templateB = new InvoiceTemplate
        {
            Id = 2,
            TenantId = 1,
            Name = "Pirnav Gemini Modern",
            Style = DomainStyle.Professional,
            Status = DomainStatus.Active,
            IsDefault = true,
            CurrentVersionNumber = 1,
            ActiveVersionId = 20,
            Versions = new List<TemplateVersion>
            {
                new()
                {
                    Id = 20,
                    TemplateId = 2,
                    TenantId = 1,
                    VersionNumber = 1,
                    Status = DomainStatus.Active,
                    BrandingJson = "{\"PrimaryColor\":\"#137E88\"}",
                    CompanyDetailsJson = "{\"CompanyName\":\"Acme\"}",
                    LayoutJson = "{\"TemplateDesign\":\"GalleryModern\"}",
                    PaymentInstructionsJson = "{}",
                    TermsJson = "{}"
                }
            }
        };

        var issuedInvoice = new Invoice
        {
            Id = 200,
            TenantId = 1,
            InvoiceNumber = "INV-2026-0009",
            CustomerId = 1,
            InvoiceDate = DateTime.UtcNow,
            DueDate = DateTime.UtcNow.AddDays(15),
            Status = "Issued",
            Customer = new Customer { Id = 1, TenantId = 1, Name = "Client", Email = "c@test.com" },
            Items = new List<InvoiceItem>
            {
                new() { Id = 1, Description = "Consulting", Quantity = 1, UnitPrice = 1000m, TaxRate = 0m, TotalAmount = 1000m }
            },
            TotalAmount = 1000m,
            BalanceAmount = 1000m
        };

        var existingDraftDoc = new GeneratedDocument
        {
            Id = 900,
            TenantId = 1,
            InvoiceId = 200,
            StoragePath = "/docs/draft-200.pdf",
            FileName = "DRAFT-200.pdf",
            FileSizeBytes = 100,
            CreatedAtUtc = DateTime.UtcNow.AddMinutes(-5)
        };

        var existingDraftSnapshot = new InvoiceSnapshot
        {
            Id = 901,
            TenantId = 1,
            InvoiceId = 200,
            InvoiceNumber = "DRAFT-200",
            TemplateVersionId = 10,
            SnapshotDataJson = "{}",
            TemplateConfigJson = "{\"VersionNumber\":1,\"Layout\":{\"TemplateDesign\":\"GalleryStandard\"}}"
        };

        var mockPrefRepo = new Mock<ITenantDocumentPreferenceRepository>();
        mockPrefRepo.Setup(r => r.GetByTenantIdAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantDocumentPreference
            {
                TenantId = 1,
                InvoiceUseProtectedDefault = false,
                InvoiceTemplateId = 2
            });

        _mockTemplateRepo.Setup(r => r.GetByIdAsync(2, 1, true)).ReturnsAsync(templateB);
        _mockInvoiceRepo.Setup(r => r.GetByIdAsync(200, 1)).ReturnsAsync(issuedInvoice);
        _mockDocumentRepo.Setup(r => r.GetByInvoiceIdAsync(200, 1)).ReturnsAsync(existingDraftDoc);
        _mockSnapshotRepo.Setup(r => r.GetByInvoiceIdAsync(200, 1)).ReturnsAsync(existingDraftSnapshot);
        _mockStorage.Setup(s => s.ExistsAsync("/docs/draft-200.pdf", 1, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _mockStorage.Setup(s => s.SaveDocumentAsync(It.IsAny<byte[]>(), "INV-2026-0009.pdf", "application/pdf", 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync("/docs/inv-200.pdf");
        _mockSnapshotRepo.Setup(r => r.UpdateAsync(existingDraftSnapshot)).Returns(Task.CompletedTask);
        _mockDocumentRepo.Setup(r => r.UpdateAsync(existingDraftDoc)).Returns(Task.CompletedTask);

        var service = new InvoiceTemplateService(
            _mockTemplateRepo.Object,
            _mockSnapshotRepo.Object,
            _mockDocumentRepo.Object,
            _mockInvoiceRepo.Object,
            _pdfEngine,
            _mockStorage.Object,
            preferenceRepository: mockPrefRepo.Object);

        var response = await service.GenerateInvoicePdfAsync(new GenerateInvoicePdfRequest
        {
            InvoiceId = 200,
            ForceRegenerate = false
        }, 1, "Admin");

        Assert.False(response.IsHistoricalReproduction);
        Assert.Equal(20, existingDraftSnapshot.TemplateVersionId);
        Assert.Equal("INV-2026-0009", existingDraftSnapshot.InvoiceNumber);
        Assert.Contains("#137E88", existingDraftSnapshot.TemplateConfigJson);
    }

    [Fact]
    public async Task QuotationPdf_UsesSelectedQuotationTemplate_AndFreezesOnSend()
    {
        var templateA = new InvoiceTemplate
        {
            Id = 11,
            TenantId = 1,
            Name = "Classic Burgundy",
            Style = DomainStyle.Professional,
            Status = DomainStatus.Active,
            CurrentVersionNumber = 1,
            ActiveVersionId = 110,
            Versions = new List<TemplateVersion>
            {
                new()
                {
                    Id = 110,
                    TemplateId = 11,
                    TenantId = 1,
                    VersionNumber = 1,
                    Status = DomainStatus.Active,
                    BrandingJson = "{\"PrimaryColor\":\"#7F1D1D\"}",
                    CompanyDetailsJson = "{\"CompanyName\":\"Acme\"}",
                    LayoutJson = "{\"TemplateDesign\":\"GalleryProfessional\"}",
                    PaymentInstructionsJson = "{}",
                    TermsJson = "{}"
                }
            }
        };

        var templateB = new InvoiceTemplate
        {
            Id = 12,
            TenantId = 1,
            Name = "Ocean Wave",
            Style = DomainStyle.Standard,
            Status = DomainStatus.Active,
            CurrentVersionNumber = 1,
            ActiveVersionId = 120,
            Versions = new List<TemplateVersion>
            {
                new()
                {
                    Id = 120,
                    TemplateId = 12,
                    TenantId = 1,
                    VersionNumber = 1,
                    Status = DomainStatus.Active,
                    BrandingJson = "{\"PrimaryColor\":\"#0F766E\"}",
                    CompanyDetailsJson = "{\"CompanyName\":\"Acme\"}",
                    LayoutJson = "{\"TemplateDesign\":\"WaveClean\"}",
                    PaymentInstructionsJson = "{}",
                    TermsJson = "{}"
                }
            }
        };

        var activePref = new TenantDocumentPreference { TenantId = 1, QuotationTemplateId = 11 };
        var mockPrefRepo = new Mock<ITenantDocumentPreferenceRepository>();
        mockPrefRepo.Setup(r => r.GetByTenantIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(() => activePref);

        _mockTemplateRepo.Setup(r => r.GetByIdAsync(11, 1, true)).ReturnsAsync(templateA);
        _mockTemplateRepo.Setup(r => r.GetByIdAsync(12, 1, true)).ReturnsAsync(templateB);

        var quotationPdfMock = new Mock<IQuotationPdfEngine>();
        var capturedVersions = new List<TemplateVersionDto?>();
        quotationPdfMock
            .Setup(e => e.GenerateQuotationPdf(It.IsAny<Quotation>(), It.IsAny<Tenant?>(), It.IsAny<TemplateVersionDto?>()))
            .Callback<Quotation, Tenant?, TemplateVersionDto?>((_, _, tv) => capturedVersions.Add(tv))
            .Returns(new byte[] { 1, 2, 3 });

        var service = new InvoiceTemplateService(
            _mockTemplateRepo.Object,
            _mockSnapshotRepo.Object,
            _mockDocumentRepo.Object,
            _mockInvoiceRepo.Object,
            _pdfEngine,
            _mockStorage.Object,
            preferenceRepository: mockPrefRepo.Object,
            quotationPdfEngine: quotationPdfMock.Object);

        var quotation = new Quotation
        {
            Id = 50,
            TenantId = 1,
            QuoteNumber = "QT-2026-0050",
            Status = QuotationStatus.Draft,
            Customer = new Customer { Id = 1, TenantId = 1, Name = "Buyer", Email = "b@test.com" },
            Items = new List<QuotationItem>
            {
                new() { Id = 1, Description = "Plan", Quantity = 1, UnitPrice = 500m, TotalAmount = 500m }
            }
        };

        // 1. Draft uses Template A
        await service.GetQuotationPdfBytesAsync(quotation, 1, freezeIfIssued: false);
        Assert.Equal("#7F1D1D", capturedVersions.Last()?.Branding?.PrimaryColor);

        // 2. Switching selection updates Draft rendering immediately to Template B
        activePref.QuotationTemplateId = 12;
        await service.GetQuotationPdfBytesAsync(quotation, 1, freezeIfIssued: false);
        Assert.Equal("#0F766E", capturedVersions.Last()?.Branding?.PrimaryColor);

        // 3. Sending freezes Template B even if tenant switches back to Template A afterwards
        quotation.Status = QuotationStatus.Sent;
        await service.GetQuotationPdfBytesAsync(quotation, 1, freezeIfIssued: true);
        Assert.Equal(12, quotation.TemplateId);
        Assert.Equal(120, quotation.TemplateVersionId);
        Assert.Contains("#0F766E", quotation.TemplateConfigJson);

        activePref.QuotationTemplateId = 11;
        await service.GetQuotationPdfBytesAsync(quotation, 1, freezeIfIssued: true);
        Assert.Equal("#0F766E", capturedVersions.Last()?.Branding?.PrimaryColor);
    }

    [Fact]
    public async Task CreateAndSelectTemplate_AcceptsFormattedIndianMobileNumber_ForQuotationAndInvoice()
    {
        var templates = new List<InvoiceTemplate>();
        var nextTemplateId = 101;
        _mockTemplateRepo.Setup(r => r.ExistsByNameAsync(It.IsAny<string>(), 1, null)).ReturnsAsync(false);
        _mockTemplateRepo.Setup(r => r.AddAsync(It.IsAny<InvoiceTemplate>()))
            .Callback<InvoiceTemplate>(t =>
            {
                t.Id = nextTemplateId++;
                foreach (var v in t.Versions)
                {
                    v.Id = t.Id * 10;
                    v.TemplateId = t.Id;
                }
                templates.Add(t);
            })
            .Returns(Task.CompletedTask);
        _mockTemplateRepo.Setup(r => r.UpdateAsync(It.IsAny<InvoiceTemplate>())).Returns(Task.CompletedTask);
        _mockTemplateRepo.Setup(r => r.GetByIdAsync(It.IsAny<int>(), 1, true))
            .ReturnsAsync((int id, int tid, bool _) => templates.FirstOrDefault(t => t.Id == id && t.TenantId == tid));
        _mockTemplateRepo.Setup(r => r.ClearDefaultTemplateAsync(1, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _mockTemplateRepo.Setup(r => r.GetPagedListAsync(1, null, null, It.IsAny<DomainStatus?>(), It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync((int tid, string? _, DomainStyle? _, DomainStatus? _, int _, int _) => (templates, templates.Count));

        var pref = new TenantDocumentPreference { TenantId = 1 };
        var mockPrefRepo = new Mock<ITenantDocumentPreferenceRepository>();
        mockPrefRepo.Setup(r => r.GetByTenantIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(() => pref);
        mockPrefRepo.Setup(r => r.UpsertAsync(It.IsAny<TenantDocumentPreference>(), It.IsAny<CancellationToken>()))
            .Callback<TenantDocumentPreference, CancellationToken>((p, _) =>
            {
                pref.InvoiceTemplateId = p.InvoiceTemplateId;
                pref.InvoiceUseProtectedDefault = p.InvoiceUseProtectedDefault;
                pref.QuotationTemplateId = p.QuotationTemplateId;
            })
            .ReturnsAsync(() => pref);

        var service = new InvoiceTemplateService(
            _mockTemplateRepo.Object,
            _mockSnapshotRepo.Object,
            _mockDocumentRepo.Object,
            _mockInvoiceRepo.Object,
            _pdfEngine,
            _mockStorage.Object,
            preferenceRepository: mockPrefRepo.Object);

        var quotationPreset = await service.CreateTemplateAsync(new CreateTemplateRequest
        {
            Name = "Compact Sage",
            Style = ContractStyle.Compact,
            CompanyDetails = new CompanyDetailsConfigDto
            {
                CompanyName = "Acme Technologies",
                Phone = "+91 9876543210"
            },
            Layout = new LayoutConfigDto { TemplateDesign = "GalleryCompact" }
        }, tenantId: 1, user: "AcmeAdmin");

        var invoicePreset = await service.CreateTemplateAsync(new CreateTemplateRequest
        {
            Name = "Terracotta Studio",
            Style = ContractStyle.Standard,
            CompanyDetails = new CompanyDetailsConfigDto
            {
                CompanyName = "Acme Technologies",
                Phone = "+91 98765 43210"
            },
            Layout = new LayoutConfigDto { TemplateDesign = "GalleryStandard" }
        }, tenantId: 1, user: "AcmeAdmin");

        await service.ActivateTemplateAsync(quotationPreset.Id, 1, 1, "AcmeAdmin");
        await service.ActivateTemplateAsync(invoicePreset.Id, 1, 1, "AcmeAdmin");

        var afterQtSelect = await service.SelectTemplateForDocumentAsync(new SelectDocumentTemplateRequest
        {
            DocumentType = "Quotation",
            TemplateId = quotationPreset.Id
        }, tenantId: 1, user: "AcmeAdmin");

        var afterInvSelect = await service.SelectTemplateForDocumentAsync(new SelectDocumentTemplateRequest
        {
            DocumentType = "Invoice",
            TemplateId = invoicePreset.Id
        }, tenantId: 1, user: "AcmeAdmin");

        Assert.Equal(quotationPreset.Id, afterQtSelect.QuotationTemplateId);
        Assert.Equal(quotationPreset.Id, afterInvSelect.QuotationTemplateId);
        Assert.Equal(invoicePreset.Id, afterInvSelect.InvoiceTemplateId);
    }

    [Fact]
    public async Task CreateTemplateAsync_RestoresArchivedTemplate_AndSelectsForQuotationAndInvoice()
    {
        var archivedUpdatedAt = DateTime.UtcNow.AddDays(-10);
        var archived = new InvoiceTemplate
        {
            Id = 44,
            TenantId = 1,
            Name = "Modern Teal",
            Style = DomainStyle.Standard,
            Status = DomainStatus.Archived,
            IsDefault = false,
            CurrentVersionNumber = 1,
            ActiveVersionId = 440,
            CreatedAtUtc = archivedUpdatedAt,
            UpdatedAtUtc = archivedUpdatedAt,
            Versions = new List<TemplateVersion>
            {
                new()
                {
                    Id = 440,
                    TemplateId = 44,
                    TenantId = 1,
                    VersionNumber = 1,
                    Status = DomainStatus.Active,
                    BrandingJson = "{\"PrimaryColor\":\"#087E8B\"}",
                    CompanyDetailsJson = "{\"CompanyName\":\"Acme\"}",
                    LayoutJson = "{\"TemplateDesign\":\"GalleryStandard\"}",
                    PaymentInstructionsJson = "{}",
                    TermsJson = "{}"
                }
            }
        };

        _mockTemplateRepo.Setup(r => r.GetByNameAsync("Modern Teal", 1)).ReturnsAsync(archived);
        _mockTemplateRepo.Setup(r => r.GetByIdAsync(44, 1, true)).ReturnsAsync(archived);
        _mockTemplateRepo.Setup(r => r.AddVersionAsync(It.IsAny<TemplateVersion>()))
            .Callback<TemplateVersion>(v => v.Id = 441)
            .Returns(Task.CompletedTask);
        _mockTemplateRepo.Setup(r => r.UpdateVersionAsync(It.IsAny<TemplateVersion>())).Returns(Task.CompletedTask);
        _mockTemplateRepo.Setup(r => r.UpdateAsync(It.IsAny<InvoiceTemplate>())).Returns(Task.CompletedTask);
        _mockTemplateRepo.Setup(r => r.ClearDefaultTemplateAsync(1, 44, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var pref = new TenantDocumentPreference { TenantId = 1 };
        var mockPrefRepo = new Mock<ITenantDocumentPreferenceRepository>();
        mockPrefRepo.Setup(r => r.GetByTenantIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(() => pref);
        mockPrefRepo.Setup(r => r.UpsertAsync(It.IsAny<TenantDocumentPreference>(), It.IsAny<CancellationToken>()))
            .Callback<TenantDocumentPreference, CancellationToken>((p, _) =>
            {
                pref.InvoiceTemplateId = p.InvoiceTemplateId;
                pref.InvoiceUseProtectedDefault = p.InvoiceUseProtectedDefault;
                pref.QuotationTemplateId = p.QuotationTemplateId;
            })
            .ReturnsAsync(() => pref);

        var service = new InvoiceTemplateService(
            _mockTemplateRepo.Object,
            _mockSnapshotRepo.Object,
            _mockDocumentRepo.Object,
            _mockInvoiceRepo.Object,
            _pdfEngine,
            _mockStorage.Object,
            preferenceRepository: mockPrefRepo.Object);

        var restored = await service.CreateTemplateAsync(new CreateTemplateRequest
        {
            Name = "Modern Teal",
            Style = ContractStyle.Standard,
            CompanyDetails = new CompanyDetailsConfigDto { CompanyName = "Acme", Phone = "+919876543210" },
            Layout = new LayoutConfigDto { TemplateDesign = "GalleryStandard" }
        }, tenantId: 1, user: "AcmeAdmin");

        Assert.Equal(44, restored.Id);
        Assert.Equal(2, restored.CurrentVersionNumber);
        Assert.Equal(ContractStatus.Draft, restored.Status);

        await service.ActivateTemplateAsync(44, null, 1, "AcmeAdmin");
        var selQt = await service.SelectTemplateForDocumentAsync(new SelectDocumentTemplateRequest
        {
            DocumentType = "Quotation",
            TemplateId = 44
        }, tenantId: 1, user: "AcmeAdmin");

        Assert.Equal(44, selQt.QuotationTemplateId);
        Assert.Equal(DomainStatus.Active, archived.Status);
        Assert.True(archived.UpdatedAtUtc > archivedUpdatedAt);
    }
}

using Billing.Application.Interfaces;
using Billing.Application.Services;
using Billing.Contracts.InvoiceTemplate;
using Billing.Domain.Entities;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.Text;

namespace Billing.Infrastructure.Services;

/// <summary>
/// High-performance C# server-side PDF generation engine using QuestPDF for Quotations.
/// Implements the official quotation visual design template matching the front-end design sheet.
/// </summary>
public class QuestPdfQuotationEngine : IQuotationPdfEngine
{
    private const string PrimaryBrown = "#5A2508";
    private const string TerracottaOrange = "#C4693A";
    private const string SampleBeige = "#F3E7D7";
    private const string CreamBackground = "#FBF7F2";
    private const string BorderLineColor = "#D8B9A8";
    private const string DarkTextColor = "#222222";
    private const string MutedTextColor = "#666666";

    static QuestPdfQuotationEngine()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = true;
        QuestPDF.Settings.ThrowOnMissingFontFamilies = false;
    }

    public byte[] GenerateQuotationPdf(Quotation quotation, Tenant? tenant = null)
    {
        ArgumentNullException.ThrowIfNull(quotation);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                ApplyPageSetup(page);
                ComposeHeader(page.Header(), quotation, tenant);
                ComposeContent(page.Content(), quotation, tenant);
                ComposeFooter(page.Footer(), quotation, tenant);
            });
        });

        return document.GeneratePdf();
    }

    public byte[] GenerateQuotationPdf(Quotation quotation, Tenant? tenant, TemplateVersionDto? templateVersion)
    {
        ArgumentNullException.ThrowIfNull(quotation);

        if (templateVersion == null)
        {
            return GenerateQuotationPdf(quotation, tenant);
        }

        var effectiveTemplate = CloneWithTenantFallback(templateVersion, tenant);
        var snapshot = BuildQuotationSnapshot(quotation, effectiveTemplate);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                QuestPdfCustomizableRenderer.ComposePage(page, snapshot, effectiveTemplate);
            });
        });

        return document.GeneratePdf();
    }

    private static TemplateVersionDto CloneWithTenantFallback(TemplateVersionDto source, Tenant? tenant)
    {
        var company = source.CompanyDetails ?? new CompanyDetailsConfigDto();
        var mergedCompany = new CompanyDetailsConfigDto
        {
            CompanyName = !string.IsNullOrWhiteSpace(company.CompanyName) ? company.CompanyName : (tenant?.Name ?? "Your Company Name"),
            LegalName = company.LegalName,
            TaxId = !string.IsNullOrWhiteSpace(company.TaxId ?? company.RegistrationNumber) ? (company.TaxId ?? company.RegistrationNumber) : tenant?.TaxId,
            RegistrationNumber = company.RegistrationNumber,
            Email = !string.IsNullOrWhiteSpace(company.Email) ? company.Email : tenant?.CompanyEmail,
            Phone = !string.IsNullOrWhiteSpace(company.Phone) ? company.Phone : tenant?.Phone,
            Website = company.Website,
            AddressLine1 = !string.IsNullOrWhiteSpace(company.AddressLine1) ? company.AddressLine1 : tenant?.Address,
            AddressLine2 = company.AddressLine2,
            City = company.City,
            State = company.State,
            PostalCode = company.PostalCode,
            Country = company.Country
        };

        return new TemplateVersionDto
        {
            Id = source.Id,
            TemplateId = source.TemplateId,
            IsCurrent = source.IsCurrent,
            VersionNumber = source.VersionNumber,
            Status = source.Status,
            VersionDescription = source.VersionDescription,
            Branding = source.Branding ?? new BrandingConfigDto(),
            CompanyDetails = mergedCompany,
            Layout = source.Layout ?? new LayoutConfigDto(),
            PaymentInstructions = source.PaymentInstructions ?? new PaymentInstructionsConfigDto(),
            Terms = source.Terms ?? new TermsConfigDto(),
            CreatedAtUtc = source.CreatedAtUtc,
            CreatedBy = source.CreatedBy
        };
    }

    private static InvoiceSnapshotDto BuildQuotationSnapshot(Quotation quotation, TemplateVersionDto template)
    {
        var customer = quotation.Customer;
        var currency = !string.IsNullOrWhiteSpace(quotation.CurrencyCode)
            ? quotation.CurrencyCode.Trim().ToUpperInvariant()
            : (!string.IsNullOrWhiteSpace(customer?.Currency) ? customer.Currency.Trim().ToUpperInvariant() : (template.Layout.CurrencyCode ?? "INR"));
        var symbol = CurrencyCatalog.GetSymbol(currency);
        var baseCurrency = !string.IsNullOrWhiteSpace(quotation.BaseCurrencyCode) ? quotation.BaseCurrencyCode.Trim().ToUpperInvariant() : "INR";

        var billingAddress = string.Join(", ", new[]
        {
            customer?.Address,
            customer?.City,
            customer?.State,
            customer?.PostalCode,
            customer?.Country
        }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));

        var items = (quotation.Items ?? Array.Empty<QuotationItem>())
            .OrderBy(i => i.Id)
            .Select(i => new InvoiceItemSnapshotDto
            {
                ItemId = i.Id,
                ItemName = !string.IsNullOrWhiteSpace(i.Product?.Name) ? i.Product.Name : (!string.IsNullOrWhiteSpace(i.Description) ? i.Description : "Quotation Item"),
                Description = string.IsNullOrWhiteSpace(i.BillingCycle)
                    ? (i.Description ?? i.Product?.Description)
                    : string.Join(" — ", new[]
                    {
                        i.Description ?? i.Product?.Description,
                        string.Equals(i.BillingCycle, "Custom", StringComparison.OrdinalIgnoreCase)
                            ? $"Custom Plan ({i.CustomDurationDays ?? 0} days)"
                            : $"{(string.Equals(i.BillingCycle, "HalfYearly", StringComparison.OrdinalIgnoreCase) ? "Half-Yearly" : i.BillingCycle)} Plan"
                    }.Where(s => !string.IsNullOrWhiteSpace(s))),
                HsnSacCode = i.HSNSAC,
                Quantity = i.Quantity,
                Unit = !string.IsNullOrWhiteSpace(i.BillingCycle)
                    ? (string.Equals(i.BillingCycle, "Custom", StringComparison.OrdinalIgnoreCase)
                        ? $"{i.CustomDurationDays ?? 0}d"
                        : (string.Equals(i.BillingCycle, "HalfYearly", StringComparison.OrdinalIgnoreCase) ? "Half-Yearly" : i.BillingCycle))
                    : (i.Product?.Unit ?? "Unit"),
                UnitPrice = i.UnitPrice,
                DiscountType = i.DiscountType,
                DiscountRate = i.DiscountRate,
                DiscountAmount = i.DiscountAmount,
                TaxType = i.TaxType,
                TaxRatePercent = i.TaxRate ?? 0m,
                TaxAmount = i.TaxAmount,
                LineTotal = i.TotalAmount
            })
            .ToList();

        var breakdowns = new List<TaxBreakdownSnapshotDto>();
        if (quotation.TaxAmount > 0m)
        {
            var rated = items.Where(i => i.TaxRatePercent > 0m && i.TaxAmount > 0m).ToList();
            if (rated.Count > 0)
            {
                foreach (var grp in rated.GroupBy(i => i.TaxRatePercent))
                {
                    var groupTax = grp.Sum(x => x.TaxAmount);
                    var groupTaxable = Math.Round(Math.Max(0m, grp.Sum(x => x.LineTotal - x.TaxAmount)), 2, MidpointRounding.AwayFromZero);
                    var halfRate = grp.Key / 2m;
                    var cgst = Math.Round(groupTax / 2m, 2, MidpointRounding.AwayFromZero);
                    var sgst = groupTax - cgst;
                    breakdowns.Add(new TaxBreakdownSnapshotDto { TaxName = "CGST", RatePercent = halfRate, TaxableAmount = groupTaxable, TaxAmount = cgst });
                    breakdowns.Add(new TaxBreakdownSnapshotDto { TaxName = "SGST", RatePercent = halfRate, TaxableAmount = groupTaxable, TaxAmount = sgst });
                }
            }
            else
            {
                var taxable = Math.Max(0m, quotation.Subtotal - quotation.DiscountAmount);
                var cgst = Math.Round(quotation.TaxAmount / 2m, 2, MidpointRounding.AwayFromZero);
                var sgst = quotation.TaxAmount - cgst;
                breakdowns.Add(new TaxBreakdownSnapshotDto { TaxName = "CGST", RatePercent = 0m, TaxableAmount = taxable, TaxAmount = cgst });
                breakdowns.Add(new TaxBreakdownSnapshotDto { TaxName = "SGST", RatePercent = 0m, TaxableAmount = taxable, TaxAmount = sgst });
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
            BaseCurrencyCode = baseCurrency,
            ExchangeRate = quotation.ExchangeRate > 0m ? quotation.ExchangeRate : 1m,
            OriginalSubtotal = quotation.OriginalSubtotal > 0m ? quotation.OriginalSubtotal : quotation.Subtotal,
            OriginalTotalDiscount = quotation.OriginalDiscountAmount,
            OriginalTotalTax = quotation.OriginalTaxAmount,
            OriginalTotalAdditionalCharges = quotation.OriginalChargesAmount,
            OriginalGrandTotal = quotation.OriginalTotalAmount > 0m ? quotation.OriginalTotalAmount : quotation.TotalAmount,
            ExchangeRateProvider = quotation.ExchangeRateProvider,
            ExchangeRateTimestamp = quotation.ExchangeRateTimestamp,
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
                BillingAddress = string.IsNullOrWhiteSpace(billingAddress) ? null : billingAddress,
                ShippingAddress = string.IsNullOrWhiteSpace(billingAddress) ? null : billingAddress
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

    private static void ApplyPageSetup(PageDescriptor page)
    {
        page.Size(PageSizes.A4);
        page.MarginTop(10, Unit.Millimetre);
        page.MarginBottom(10, Unit.Millimetre);
        page.MarginLeft(12, Unit.Millimetre);
        page.MarginRight(12, Unit.Millimetre);
        page.PageColor(Colors.White);
        page.DefaultTextStyle(x => x.FontFamily("Segoe UI").FontSize(8.5f).FontColor(DarkTextColor));
    }

    private static void ComposeHeader(IContainer header, Quotation quotation, Tenant? tenant)
    {
        var (brandName, brandSubtitle, brandTagline) = ResolveBrandDetails(tenant);
        var companyName = $"{brandName} {brandSubtitle}".Trim();
        var address = !string.IsNullOrWhiteSpace(tenant?.Address) ? tenant.Address : "Hyderabad, Telangana";
        var phone = !string.IsNullOrWhiteSpace(tenant?.Phone) ? tenant.Phone : "+91 9876543210";
        var email = !string.IsNullOrWhiteSpace(tenant?.CompanyEmail) ? tenant.CompanyEmail : "info@acmetech.com";
        var taxId = !string.IsNullOrWhiteSpace(tenant?.TaxId) ? tenant.TaxId : "GSTIN12345";
        const string website = "https://www.pirnav.com/";

        header.Column(col =>
        {
            // 1. Stylized Brand Header with 112-degree angled diagonal ribbon and beige contact zone
            col.Item().PaddingBottom(8).Height(85).Layers(layers =>
            {
                // Background Layer: SVG with left white, middle diagonal orange stripe, right sample beige
                const string headerBgSvg =
                    "<svg viewBox=\"0 0 527 85\" width=\"527\" height=\"85\" xmlns=\"http://www.w3.org/2000/svg\" preserveAspectRatio=\"none\">" +
                    "  <polygon points=\"0,0 250,0 216,85 0,85\" fill=\"#FFFFFF\"/>" +
                    "  <polygon points=\"250,0 274,0 240,85 216,85\" fill=\"#C4693A\"/>" +
                    "  <polygon points=\"274,0 527,0 527,85 240,85\" fill=\"#F3E7D7\"/>" +
                    "  <line x1=\"0\" y1=\"84.5\" x2=\"527\" y2=\"84.5\" stroke=\"#C4693A\" stroke-width=\"1\"/>" +
                    "</svg>";

                layers.Layer().Svg(headerBgSvg);

                // Foreground Content Layer
                layers.PrimaryLayer().PaddingVertical(6).PaddingHorizontal(8).Row(row =>
                {
                    // Left Brand Block
                    row.ConstantItem(210).Row(leftRow =>
                    {
                        var initial = !string.IsNullOrWhiteSpace(brandName) ? brandName[0].ToString().ToUpperInvariant() : "A";

                        leftRow.ConstantItem(46).Height(46).Background("#F5EBE1").Border(1).BorderColor(BorderLineColor).AlignCenter().AlignMiddle()
                            .Text(initial).FontSize(24).Bold().FontColor(TerracottaOrange);

                        leftRow.RelativeItem().PaddingLeft(10).Column(brandCol =>
                        {
                            brandCol.Item().Text(brandName).FontSize(17).Bold().FontColor(DarkTextColor);
                            brandCol.Item().Text(brandSubtitle).FontSize(9).Bold().LetterSpacing(0.25f).FontColor(DarkTextColor);
                            brandCol.Item().PaddingTop(3).Text(brandTagline).FontSize(7.2f).FontColor(MutedTextColor);
                        });
                    });

                    // Spacer across the diagonal slant
                    row.ConstantItem(60);

                    // Right Contact Card (over the beige polygon)
                    row.RelativeItem().PaddingLeft(6).Column(contactCol =>
                    {
                        contactCol.Item().Text(companyName).FontSize(9.5f).Bold().FontColor(DarkTextColor);
                        contactCol.Item().Text($"●  {address}").FontSize(7.8f).FontColor(DarkTextColor);
                        contactCol.Item().Text($"☎  Ph: {phone}").FontSize(7.8f).FontColor(DarkTextColor);
                        contactCol.Item().Text($"✉  Email: {email}").FontSize(7.8f).FontColor(DarkTextColor);
                        contactCol.Item().Text($"▣  GSTIN: {taxId}").FontSize(7.8f).FontColor(DarkTextColor);
                        contactCol.Item().Text($"◎  {website}").FontSize(7.8f).FontColor(DarkTextColor);
                    });
                });
            });

            // 2. Title, Barcode & Quotation Meta Row
            col.Item().PaddingVertical(6).Row(titleRow =>
            {
                // Title
                titleRow.RelativeItem().Column(c =>
                {
                    c.Item().Text("QUOTATION").FontSize(20).ExtraBold().FontColor(PrimaryBrown);
                    c.Item().Text("Quality Products | Best Prices | Trusted Always").FontSize(7.5f).FontColor(MutedTextColor);
                });

                // Barcode Box
                titleRow.ConstantItem(155).Border(0.6f).BorderColor("#C4693A").Background("#FFFFFF").Padding(4).Column(barcodeCol =>
                {
                    barcodeCol.Item().AlignCenter().Element(c => RenderBarcodeLines(c, quotation.QuoteNumber, TerracottaOrange));
                    barcodeCol.Item().PaddingTop(2).AlignCenter().Text(quotation.QuoteNumber).FontSize(7.5f).Bold().FontColor(DarkTextColor);
                });

                // Meta Box (with plenty of width to guarantee single-line fit)
                titleRow.ConstantItem(165).PaddingLeft(8).Border(0.6f).BorderColor(BorderLineColor).Background("#F7FBFF").Padding(6).Column(metaCol =>
                {
                    metaCol.Item().Row(r =>
                    {
                        r.ConstantItem(65).Text("Quotation No").FontSize(7.5f).FontColor(MutedTextColor);
                        r.ConstantItem(8).Text(":").FontSize(7.5f);
                        r.RelativeItem().AlignRight().Text(quotation.QuoteNumber).FontSize(7.5f).Bold().FontColor(DarkTextColor);
                    });
                    metaCol.Item().Row(r =>
                    {
                        r.ConstantItem(65).Text("Quotation Date").FontSize(7.5f).FontColor(MutedTextColor);
                        r.ConstantItem(8).Text(":").FontSize(7.5f);
                        r.RelativeItem().AlignRight().Text(quotation.QuotationDate.ToString("dd-MM-yyyy")).FontSize(7.5f).Bold().FontColor(DarkTextColor);
                    });
                    if (quotation.ValidUntil > DateTime.MinValue)
                    {
                        metaCol.Item().Row(r =>
                        {
                            r.ConstantItem(65).Text("Valid Until").FontSize(7.5f).FontColor(MutedTextColor);
                            r.ConstantItem(8).Text(":").FontSize(7.5f);
                            r.RelativeItem().AlignRight().Text(quotation.ValidUntil.ToString("dd-MM-yyyy")).FontSize(7.5f).Bold().FontColor(DarkTextColor);
                        });
                    }
                });
            });
        });
    }

    private static void ComposeContent(IContainer content, Quotation quotation, Tenant? tenant)
    {
        var (brandName, _, _) = ResolveBrandDetails(tenant);
        var customer = quotation.Customer;
        var customerName = customer?.Name ?? "Customer";

        var addressParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(customer?.Address)) addressParts.Add(customer.Address.Trim());
        if (!string.IsNullOrWhiteSpace(customer?.City)) addressParts.Add(customer.City.Trim());
        if (!string.IsNullOrWhiteSpace(customer?.State)) addressParts.Add(customer.State.Trim());
        if (!string.IsNullOrWhiteSpace(customer?.PostalCode)) addressParts.Add(customer.PostalCode.Trim());
        if (!string.IsNullOrWhiteSpace(customer?.Country)) addressParts.Add(customer.Country.Trim());
        var billingAddress = string.Join(", ", addressParts);

        var customerTaxId = !string.IsNullOrWhiteSpace(customer?.TaxId) ? customer.TaxId : "—";
        var customerPhone = !string.IsNullOrWhiteSpace(customer?.Phone) ? customer.Phone : "—";
        var customerEmail = !string.IsNullOrWhiteSpace(customer?.Email) ? customer.Email : "—";

        var currencyCode = !string.IsNullOrWhiteSpace(quotation.CurrencyCode)
            ? quotation.CurrencyCode.Trim().ToUpperInvariant()
            : (!string.IsNullOrWhiteSpace(customer?.Currency) ? customer.Currency.Trim().ToUpperInvariant() : "INR");
        var currencySymbol = CurrencyCatalog.GetSymbol(currencyCode);
        var decFmt = $"N{CurrencyCatalog.GetDecimalPlaces(currencyCode)}";
        var baseCurrency = !string.IsNullOrWhiteSpace(quotation.BaseCurrencyCode) ? quotation.BaseCurrencyCode.Trim().ToUpperInvariant() : "INR";

        content.Column(col =>
        {
            // Bill To Box (Matching Image 2 clean card design)
            col.Item().PaddingBottom(10).Border(0.6f).BorderColor(BorderLineColor).Padding(8).Column(c =>
            {
                c.Item().Row(r =>
                {
                    r.ConstantItem(16).Text("👤").FontSize(9).FontColor(PrimaryBrown);
                    r.RelativeItem().Text("Bill To").FontSize(9.5f).Bold().FontColor(PrimaryBrown);
                });

                c.Item().PaddingTop(4).Text(customerName).FontSize(11).Bold().FontColor(DarkTextColor);
                if (!string.IsNullOrWhiteSpace(billingAddress))
                {
                    c.Item().PaddingTop(1).Text(billingAddress).FontSize(8f).FontColor(DarkTextColor);
                }
                c.Item().PaddingTop(3).Row(r =>
                {
                    r.ConstantItem(55).Text("GSTIN").FontSize(8f).FontColor(MutedTextColor);
                    r.RelativeItem().Text(customerTaxId).FontSize(8f).Bold().FontColor(DarkTextColor);
                });
                c.Item().Row(r =>
                {
                    r.ConstantItem(55).Text("Mobile").FontSize(8f).FontColor(MutedTextColor);
                    r.RelativeItem().Text(customerPhone).FontSize(8f).Bold().FontColor(DarkTextColor);
                });
                c.Item().Row(r =>
                {
                    r.ConstantItem(55).Text("Email").FontSize(8f).FontColor(MutedTextColor);
                    r.RelativeItem().Text(customerEmail).FontSize(8f).Bold().FontColor(DarkTextColor);
                });
            });

            // Items Table
            col.Item().PaddingBottom(10).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(28); // No.
                    columns.RelativeColumn(3);  // Item Description
                    columns.ConstantColumn(42); // Qty
                    columns.ConstantColumn(75); // Unit Price
                    columns.ConstantColumn(68); // Discount
                    columns.ConstantColumn(52); // Tax (%)
                    columns.ConstantColumn(78); // Amount
                });

                table.Header(h =>
                {
                    h.Cell().Element(HeaderStyle).AlignCenter().Text("No.");
                    h.Cell().Element(HeaderStyle).Text("Item Description");
                    h.Cell().Element(HeaderStyle).AlignCenter().Text("Qty");
                    h.Cell().Element(HeaderStyle).AlignRight().Text($"Unit Price ({currencySymbol})");
                    h.Cell().Element(HeaderStyle).AlignRight().Text($"Discount ({currencySymbol})");
                    h.Cell().Element(HeaderStyle).AlignCenter().Text("Tax (%)");
                    h.Cell().Element(HeaderStyle).AlignRight().Text($"Amount ({currencySymbol})");
                });

                var index = 1;
                foreach (var item in quotation.Items)
                {
                    var isEven = index % 2 == 0;
                    var rowBg = isEven ? CreamBackground : "#FFFFFF";

                    table.Cell().Element(c => RowStyle(c, rowBg)).AlignCenter().Text(index.ToString());
                    table.Cell().Element(c => RowStyle(c, rowBg)).Column(descCol =>
                    {
                        var productName = item.Product?.Name ?? item.Description;
                        descCol.Item().Text(productName).FontSize(8.5f).Bold();
                        if (!string.IsNullOrWhiteSpace(item.Description) && !string.Equals(productName, item.Description, StringComparison.OrdinalIgnoreCase))
                        {
                            descCol.Item().Text(item.Description).FontSize(7.5f).FontColor(MutedTextColor);
                        }
                    });
                    table.Cell().Element(c => RowStyle(c, rowBg)).AlignCenter().Text(item.Quantity.ToString("0.####"));
                    table.Cell().Element(c => RowStyle(c, rowBg)).AlignRight().Text(item.UnitPrice.ToString(decFmt));
                    table.Cell().Element(c => RowStyle(c, rowBg)).AlignRight().Text(item.DiscountAmount.ToString(decFmt));
                    var taxLabel = item.TaxRate.HasValue && item.TaxRate.Value > 0 ? $"{item.TaxRate.Value:0.#}%" : (string.IsNullOrWhiteSpace(item.TaxType) ? "0%" : item.TaxType);
                    table.Cell().Element(c => RowStyle(c, rowBg)).AlignCenter().Text(taxLabel);
                    table.Cell().Element(c => RowStyle(c, rowBg)).AlignRight().Text(item.TotalAmount.ToString(decFmt)).Bold();

                    index++;
                }

                static IContainer HeaderStyle(IContainer container) =>
                    container.Background(SampleBeige).BorderBottom(1).BorderColor(TerracottaOrange).PaddingVertical(5).PaddingHorizontal(4)
                        .DefaultTextStyle(t => t.FontSize(8f).Bold().FontColor(PrimaryBrown));

                static IContainer RowStyle(IContainer container, string bgColor) =>
                    container.Background(bgColor).BorderBottom(0.5f).BorderColor("#E8DDD5").PaddingVertical(4).PaddingHorizontal(4);
            });

            // Summary & Totals Box
            col.Item().PaddingBottom(10).AlignRight().Width(260).Border(0.5f).BorderColor(BorderLineColor).Background(CreamBackground).Column(summary =>
            {
                var taxable = Math.Max(0, quotation.Subtotal - quotation.DiscountAmount);

                SummaryRow(summary, "Sub Total", $"{currencySymbol} {quotation.Subtotal.ToString(decFmt)}");
                SummaryRow(summary, "Total Discount", $"{currencySymbol} {quotation.DiscountAmount.ToString(decFmt)}");
                SummaryRow(summary, "Taxable Amount", $"{currencySymbol} {taxable.ToString(decFmt)}");
                SummaryRow(summary, "Tax (GST)", $"{currencySymbol} {quotation.TaxAmount.ToString(decFmt)}");

                if (quotation.ChargesAmount > 0)
                {
                    SummaryRow(summary, "Additional Charges", $"{currencySymbol} {quotation.ChargesAmount.ToString(decFmt)}");
                }

                // Grand Total
                summary.Item().Background(SampleBeige).BorderTop(1).BorderBottom(1).BorderColor(TerracottaOrange).PaddingVertical(4).PaddingHorizontal(8).Row(r =>
                {
                    r.RelativeItem().Text($"Total Payable ({currencyCode})").FontSize(9.5f).Bold().FontColor(PrimaryBrown);
                    r.ConstantItem(110).AlignRight().Text($"{currencySymbol} {quotation.TotalAmount.ToString(decFmt)}").FontSize(11f).Bold().FontColor(PrimaryBrown);
                });

                if (!string.Equals(baseCurrency, currencyCode, StringComparison.OrdinalIgnoreCase) && quotation.ExchangeRate > 0m)
                {
                    SummaryRow(summary, $"Rate (1 {baseCurrency})", $"{quotation.ExchangeRate:0.######} {currencyCode}");
                    if (quotation.OriginalTotalAmount > 0m)
                    {
                        var baseSym = CurrencyCatalog.GetSymbol(baseCurrency);
                        var baseFmt = $"N{CurrencyCatalog.GetDecimalPlaces(baseCurrency)}";
                        SummaryRow(summary, $"Base ({baseCurrency})", $"{baseSym} {quotation.OriginalTotalAmount.ToString(baseFmt)}");
                    }
                }

                // Amount in Words
                summary.Item().Padding(6).Column(w =>
                {
                    w.Item().Text("Amount in Words:").FontSize(7.5f).Bold().FontColor(PrimaryBrown);
                    w.Item().Text(FormatAmountInWords(quotation.TotalAmount, currencyCode)).FontSize(7.5f).Italic().FontColor(DarkTextColor);
                });
            });

            // Terms & Conditions and Signature Section
            col.Item().Row(row =>
            {
                // Terms
                row.RelativeItem(3).Border(0.5f).BorderColor(BorderLineColor).Padding(6).Column(termsCol =>
                {
                    termsCol.Item().Text("Terms & Conditions").FontSize(8f).Bold().FontColor(PrimaryBrown);

                    if (!string.IsNullOrWhiteSpace(quotation.TermsAndConditions))
                    {
                        termsCol.Item().PaddingTop(3).Text(quotation.TermsAndConditions).FontSize(7.5f).FontColor(DarkTextColor);
                    }
                    else
                    {
                        termsCol.Item().PaddingTop(2).Text("1. Goods once sold are subject to store policy.").FontSize(7.2f).FontColor(MutedTextColor);
                        termsCol.Item().Text("2. Please check quantity and products before leaving the store.").FontSize(7.2f).FontColor(MutedTextColor);
                        termsCol.Item().Text("3. GST is applicable as per product category.").FontSize(7.2f).FontColor(MutedTextColor);
                        termsCol.Item().Text("4. Keep this quotation for future reference and orders.").FontSize(7.2f).FontColor(MutedTextColor);
                        termsCol.Item().Text("5. No exchange or refund on opened products.").FontSize(7.2f).FontColor(MutedTextColor);
                    }

                    if (!string.IsNullOrWhiteSpace(quotation.Notes))
                    {
                        termsCol.Item().PaddingTop(4).Text($"Notes: {quotation.Notes}").FontSize(7.2f).Italic().FontColor(DarkTextColor);
                    }
                });

                // Signature Box
                row.ConstantItem(170).PaddingLeft(10).Border(0.5f).BorderColor(BorderLineColor).Padding(6).Column(signCol =>
                {
                    signCol.Item().AlignCenter().Text($"For {brandName} STORE").FontSize(8f).Bold().FontColor(PrimaryBrown);
                    signCol.Item().Height(34); // Space for authorized signature
                    signCol.Item().LineHorizontal(0.5f).LineColor("#A0A0A0");
                    signCol.Item().PaddingTop(2).AlignCenter().Text("Authorized Signatory").FontSize(7.5f).FontColor(MutedTextColor);
                });
            });
        });
    }

    private static void ComposeFooter(IContainer footer, Quotation quotation, Tenant? tenant)
    {
        var (brandName, _, _) = ResolveBrandDetails(tenant);
        var initial = !string.IsNullOrWhiteSpace(brandName) ? brandName[0].ToString().ToUpperInvariant() : "A";

        footer.Column(col =>
        {
            col.Item().Background(SampleBeige).BorderTop(1).BorderBottom(3).BorderColor(TerracottaOrange).PaddingVertical(4).PaddingHorizontal(8).Row(r =>
            {
                r.RelativeItem(2).Row(brandRow =>
                {
                    brandRow.ConstantItem(18).Height(18).Background("#F5EBE1").Border(0.5f).BorderColor(BorderLineColor).AlignCenter().AlignMiddle()
                        .Text(initial).FontSize(10).Bold().FontColor(TerracottaOrange);

                    brandRow.RelativeItem().PaddingLeft(6).Column(bc =>
                    {
                        bc.Item().Text($"{brandName} STORE").FontSize(8f).Bold().FontColor(DarkTextColor);
                    });
                });

                r.RelativeItem(2).AlignCenter().Text("★ Wholesale Prices").FontSize(7.5f).FontColor(DarkTextColor);
                r.RelativeItem(2).AlignCenter().Text("★ Quality Products").FontSize(7.5f).FontColor(DarkTextColor);
                r.RelativeItem(2).AlignCenter().Text("★ Bulk Purchasing").FontSize(7.5f).FontColor(DarkTextColor);
                r.RelativeItem(2).AlignRight().Text("Thank You for shopping with us!").FontSize(7.5f).Bold().Italic().FontColor(PrimaryBrown);
            });
        });
    }

    private static void SummaryRow(ColumnDescriptor col, string label, string value)
    {
        col.Item().PaddingVertical(2).PaddingHorizontal(8).Row(r =>
        {
            r.RelativeItem().Text(label).FontSize(8f).FontColor(MutedTextColor);
            r.ConstantItem(100).AlignRight().Text(value).FontSize(8f).FontColor(DarkTextColor);
        });
    }

    private static (string BrandName, string Subtitle, string Tagline) ResolveBrandDetails(Tenant? tenant)
    {
        var rawName = !string.IsNullOrWhiteSpace(tenant?.Name) ? tenant.Name : "Acme";
        var cleaned = rawName
            .Replace("technologies", "", StringComparison.OrdinalIgnoreCase)
            .Replace("STORE", "", StringComparison.OrdinalIgnoreCase)
            .Trim();

        var brand = string.IsNullOrWhiteSpace(cleaned) ? "Acme" : cleaned;
        return (brand, "STORE", "Wholesale * Retail * Bulk Supply");
    }

    private static void RenderBarcodeLines(IContainer container, string quoteNumber, string colorHex)
    {
        var pattern = CreateBarcodePattern(quoteNumber);

        container.Height(18).Row(row =>
        {
            var step = Math.Max(1, pattern.Length / 75);
            for (int i = 0; i < pattern.Length && i < 150; i += step)
            {
                if (pattern[i] == '1')
                    row.ConstantItem(1f).Background(colorHex);
                else
                    row.ConstantItem(1f);
            }
        });
    }

    private static string CreateBarcodePattern(string value)
    {
        var text = string.IsNullOrWhiteSpace(value) ? "QUOTATION" : value;
        var sb = new StringBuilder("101");
        foreach (var ch in text)
        {
            sb.Append(Convert.ToString(ch, 2).PadLeft(8, '0')).Append('0');
        }
        sb.Append("101");
        return sb.ToString();
    }

    private static string FormatAmountInWords(decimal amount, string currencyCode = "INR")
    {
        var decimals = CurrencyCatalog.GetDecimalPlaces(currencyCode);
        var normalized = Math.Round(Math.Max(0m, amount), decimals, MidpointRounding.AwayFromZero);
        var whole = decimal.ToInt64(decimal.Truncate(normalized));
        var scale = decimals == 0 ? 1m : (decimals == 3 ? 1000m : 100m);
        var fraction = decimals == 0 ? 0 : decimal.ToInt64(decimal.Round((normalized - whole) * scale, 0, MidpointRounding.AwayFromZero));
        var isInr = string.Equals(currencyCode, "INR", StringComparison.OrdinalIgnoreCase);
        var prefix = isInr ? "Rupees" : currencyCode;
        var fractionLabel = isInr ? "Paise" : (decimals == 3 ? "Fils" : "Cents");
        return fraction > 0
            ? $"{prefix} {IndianNumberWords(whole)} and {IndianNumberWords(fraction)} {fractionLabel} Only"
            : $"{prefix} {IndianNumberWords(whole)} Only";
    }

    private static string IndianNumberWords(long value)
    {
        if (value == 0) return "Zero";
        var ones = new[] { "", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen" };
        var tens = new[] { "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety" };

        string BelowThousand(long n) => n switch
        {
            < 20 => ones[n],
            < 100 => tens[n / 10] + (n % 10 > 0 ? " " + ones[n % 10] : ""),
            _ => ones[n / 100] + " Hundred" + (n % 100 > 0 ? " " + BelowThousand(n % 100) : "")
        };

        string JoinPart(long n, long divisor, string unit) =>
            IndianNumberWords(n / divisor) + " " + unit + (n % divisor > 0 ? " " + IndianNumberWords(n % divisor) : "");

        return value >= 10_000_000 ? JoinPart(value, 10_000_000, "Crore")
             : value >= 100_000 ? JoinPart(value, 100_000, "Lakh")
             : value >= 1_000 ? JoinPart(value, 1_000, "Thousand")
             : BelowThousand(value);
    }
}

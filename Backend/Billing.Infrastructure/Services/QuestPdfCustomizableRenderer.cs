using System.Text;
using Billing.Application.Common;
using Billing.Application.Services;
using Billing.Contracts.InvoiceTemplate;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using QRCoder;

namespace Billing.Infrastructure.Services;

/// <summary>
/// Separate customizable rendering layer for gallery-selected Invoice and Quotation templates.
/// Keeps the protected default invoice templates in QuestPdfInvoiceEngine untouched.
/// </summary>
internal static class QuestPdfCustomizableRenderer
{
    public static bool ShouldUseCustomizableRenderer(InvoiceSnapshotDto snapshot, TemplateVersionDto template)
    {
        if (string.Equals(snapshot.DocumentType, "Quotation", StringComparison.OrdinalIgnoreCase))
            return true;

        if (template.Layout.UsePirnavStandardLayout || template.Layout.UsePirnavSidebarLayout)
            return false;

        var design = template.Layout.TemplateDesign ?? string.Empty;
        return design.StartsWith("Gallery", StringComparison.OrdinalIgnoreCase)
            || string.Equals(design, "WaveClean", StringComparison.OrdinalIgnoreCase);
    }

    public static void ComposePage(PageDescriptor page, InvoiceSnapshotDto snapshot, TemplateVersionDto template)
    {
        var design = NormalizeDesign(template.Layout.TemplateDesign);
        if (design == "GallerySidebar")
        {
            ComposeSidebarDocument(page, snapshot, template);
            return;
        }

        var primaryHex = NormalizeHex(template.Branding.PrimaryColor, "#24476B");
        var secondaryHex = NormalizeHex(template.Branding.SecondaryColor, "#E8EFF6");
        var accentHex = NormalizeHex(template.Branding.AccentColor, "#D97706");
        var fontFamily = ResolveSafeFont(template.Branding.FontFamily);

        var isCompact = design == "GalleryCompact";
        var isWave = design == "GalleryWave" || design == "WaveClean";
        var isCorner = design == "GalleryCorner";
        var isProfessional = design == "GalleryProfessional" || design == "GalleryMinimal";

        page.Size(PageSizes.A4);
        page.MarginTop(isWave ? 0 : (isCompact ? 9 : 12), Unit.Millimetre);
        page.MarginBottom(isCompact ? 9 : 11, Unit.Millimetre);
        page.MarginLeft(isCompact ? 11 : 14, Unit.Millimetre);
        page.MarginRight(isCompact ? 11 : 14, Unit.Millimetre);
        page.PageColor(Colors.White);
        page.DefaultTextStyle(x => x.FontFamily(fontFamily).FontSize(isCompact ? 8.5f : 9.2f).FontColor(Color.FromHex("#1F2937")));

        page.Header().Column(headerCol =>
        {
            if (isWave)
            {
                headerCol.Item().ExtendHorizontal().Height(12).Background(Color.FromHex(primaryHex));
                headerCol.Item().PaddingTop(14);
            }
            else if (isProfessional)
            {
                headerCol.Item().ExtendHorizontal().Height(4).Background(Color.FromHex(accentHex));
                headerCol.Item().PaddingTop(8);
            }

            if (isCorner)
            {
                ComposeCornerHeader(headerCol, snapshot, template, primaryHex, secondaryHex, accentHex);
            }
            else
            {
                ComposeStandardOrBannerHeader(headerCol, snapshot, template, primaryHex, secondaryHex, accentHex, isCompact);
            }

            headerCol.Item().PaddingTop(8).PaddingBottom(6).LineHorizontal(isProfessional ? 2f : 1f).LineColor(Color.FromHex(isProfessional ? primaryHex : "#E5E7EB"));
        });

        page.Content().PaddingTop(isCompact ? 4 : 8).Column(col =>
        {
            ComposeMetaSection(col, snapshot, template, primaryHex, secondaryHex, accentHex, isCorner, isCompact);
            ComposeItemsTable(col, snapshot, primaryHex, secondaryHex, accentHex, isCompact, isWave);
            ComposeBottomSection(col, snapshot, template, primaryHex, secondaryHex, accentHex, isCompact);
        });

        page.Footer().Column(footerCol =>
        {
            footerCol.Item().LineHorizontal(0.8f).LineColor(Color.FromHex(secondaryHex));
            var footerNote = string.IsNullOrWhiteSpace(template.Terms.FooterNote)
                ? $"Thank you for choosing {(!string.IsNullOrWhiteSpace(template.CompanyDetails.CompanyName) ? template.CompanyDetails.CompanyName : "us")}!"
                : template.Terms.FooterNote;

            footerCol.Item().PaddingTop(4).Row(r =>
            {
                r.RelativeItem().Text(footerNote).FontSize(7.8f).FontColor(Color.FromHex("#4B5563"));
                r.ConstantItem(85).AlignRight().Text(x =>
                {
                    x.Span("Page ").FontSize(7.8f).FontColor(Color.FromHex("#6B7280"));
                    x.CurrentPageNumber().FontSize(7.8f).FontColor(Color.FromHex("#6B7280"));
                    x.Span(" of ").FontSize(7.8f).FontColor(Color.FromHex("#6B7280"));
                    x.TotalPages().FontSize(7.8f).FontColor(Color.FromHex("#6B7280"));
                });
            });
        });
    }

    private static void ComposeStandardOrBannerHeader(
        ColumnDescriptor headerCol,
        InvoiceSnapshotDto snapshot,
        TemplateVersionDto template,
        string primaryHex,
        string secondaryHex,
        string accentHex,
        bool isCompact)
    {
        var headerLayout = (template.Layout.HeaderLayout ?? "split").Trim().ToLowerInvariant();
        var isBanner = headerLayout == "banner";
        var isCentered = headerLayout == "centered";

        IContainer wrapper = isBanner
            ? headerCol.Item().Background(Color.FromHex(secondaryHex)).Border(0.6f).BorderColor(Color.FromHex(primaryHex)).CornerRadius(6).Padding(12)
            : headerCol.Item();

        if (isCentered)
        {
            wrapper.Column(centerCol =>
            {
                if (template.Layout.ShowLogo)
                {
                    RenderLogoCenteredOrAligned(centerCol.Item().AlignCenter(), template, Math.Clamp(template.Branding.LogoWidth, 48, 220), 64);
                    centerCol.Item().PaddingBottom(4);
                }

                var companyName = string.IsNullOrWhiteSpace(template.CompanyDetails.CompanyName) ? "Your Company Name" : template.CompanyDetails.CompanyName;
                centerCol.Item().AlignCenter().Text(companyName).FontSize(17).Bold().FontColor(Color.FromHex(primaryHex));
                if (!string.IsNullOrWhiteSpace(template.Terms.HeaderText))
                    centerCol.Item().AlignCenter().Text(template.Terms.HeaderText).FontSize(8.5f).Italic().FontColor(Color.FromHex(accentHex));

                var address = FormatCompanyAddress(template.CompanyDetails);
                if (!string.IsNullOrWhiteSpace(address))
                    centerCol.Item().AlignCenter().Text(address).FontSize(8f).FontColor(Color.FromHex("#4B5563"));

                var contact = FormatCompanyContact(template.CompanyDetails, template.Layout.ShowCompanyTaxId);
                if (!string.IsNullOrWhiteSpace(contact))
                    centerCol.Item().AlignCenter().Text(contact).FontSize(8f).FontColor(Color.FromHex("#4B5563"));

                centerCol.Item().PaddingTop(8).AlignCenter().Row(badgeRow =>
                {
                    badgeRow.AutoItem().Background(Color.FromHex(primaryHex)).CornerRadius(4).PaddingVertical(4).PaddingHorizontal(14).Text($"{snapshot.DocumentTitle}  # {snapshot.InvoiceNumber}").FontSize(11).Bold().FontColor(Colors.White);
                });
            });
            return;
        }

        wrapper.Row(row =>
        {
            var logoPos = (template.Branding.LogoPosition ?? "left").Trim().ToLowerInvariant();

            row.RelativeItem(6).Row(leftCluster =>
            {
                if (template.Layout.ShowLogo && logoPos == "left")
                {
                    var w = Math.Clamp(template.Branding.LogoWidth, 48, 160);
                    if (HasRenderableLogo(template.Branding.LogoUrl))
                    {
                        RenderLogoContainer(leftCluster.ConstantItem(w + 10).AlignLeft().AlignTop(), template.Branding.LogoUrl, w, 62);
                    }
                }

                leftCluster.RelativeItem().Column(c =>
                {
                    if (template.Layout.ShowLogo && logoPos == "center" && HasRenderableLogo(template.Branding.LogoUrl))
                    {
                        RenderLogoCenteredOrAligned(c.Item().AlignCenter(), template, Math.Clamp(template.Branding.LogoWidth, 48, 180), 56);
                        c.Item().PaddingBottom(4);
                    }

                    var companyName = string.IsNullOrWhiteSpace(template.CompanyDetails.CompanyName) ? "Your Company Name" : template.CompanyDetails.CompanyName;
                    c.Item().Text(companyName).FontSize(isCompact ? 14 : 16).Bold().FontColor(Color.FromHex(primaryHex));

                    if (!string.IsNullOrWhiteSpace(template.CompanyDetails.LegalName) && template.CompanyDetails.LegalName != companyName)
                        c.Item().Text(template.CompanyDetails.LegalName).FontSize(8f).FontColor(Color.FromHex("#4B5563"));

                    if (!string.IsNullOrWhiteSpace(template.Terms.HeaderText))
                        c.Item().Text(template.Terms.HeaderText).FontSize(8.5f).FontColor(Color.FromHex(accentHex)).SemiBold();

                    if (template.Layout.ShowCompanyTaxId && !string.IsNullOrWhiteSpace(template.CompanyDetails.TaxId ?? template.CompanyDetails.RegistrationNumber))
                        c.Item().Text($"GSTIN / Tax ID: {template.CompanyDetails.TaxId ?? template.CompanyDetails.RegistrationNumber}").FontSize(8f).SemiBold().FontColor(Color.FromHex("#374151"));

                    var address = FormatCompanyAddress(template.CompanyDetails);
                    if (!string.IsNullOrWhiteSpace(address))
                        c.Item().Text(address).FontSize(8f).FontColor(Color.FromHex("#4B5563"));

                    var contact = FormatCompanyContact(template.CompanyDetails, showTaxId: false);
                    if (!string.IsNullOrWhiteSpace(contact))
                        c.Item().Text(contact).FontSize(8f).FontColor(Color.FromHex("#4B5563"));

                    if (!string.IsNullOrWhiteSpace(template.CompanyDetails.Website))
                        c.Item().Text(template.CompanyDetails.Website).FontSize(8f).FontColor(Color.FromHex("#4B5563"));
                });
            });

            row.ConstantItem(12);

            row.RelativeItem(4).AlignRight().Column(rightCol =>
            {
                if (template.Layout.ShowLogo && logoPos == "right" && HasRenderableLogo(template.Branding.LogoUrl))
                {
                    RenderLogoCenteredOrAligned(rightCol.Item().AlignRight(), template, Math.Clamp(template.Branding.LogoWidth, 48, 170), 58);
                    rightCol.Item().PaddingBottom(4);
                }

                rightCol.Item().AlignRight().Background(Color.FromHex(secondaryHex)).BorderRight(3).BorderColor(Color.FromHex(accentHex)).PaddingVertical(6).PaddingHorizontal(10).Column(titleBox =>
                {
                    titleBox.Item().AlignRight().Text(snapshot.DocumentTitle).FontSize(isCompact ? 16 : 19).ExtraBold().FontColor(Color.FromHex(primaryHex));
                    titleBox.Item().AlignRight().Text($"# {snapshot.InvoiceNumber}").FontSize(10).Bold().FontColor(Color.FromHex("#1F2937"));
                    titleBox.Item().AlignRight().Text($"Status: {snapshot.Status}").FontSize(8f).Bold().FontColor(Color.FromHex(accentHex));
                });
            });
        });
    }

    private static void ComposeCornerHeader(
        ColumnDescriptor headerCol,
        InvoiceSnapshotDto snapshot,
        TemplateVersionDto template,
        string primaryHex,
        string secondaryHex,
        string accentHex)
    {
        headerCol.Item().Row(h =>
        {
            h.RelativeItem(3).Background(Color.FromHex(primaryHex)).BorderBottom(2.5f).BorderRight(2.5f).BorderColor(Color.FromHex(accentHex)).CornerRadius(5).Padding(10).Column(badge =>
            {
                badge.Item().Text(snapshot.DocumentTitle).FontSize(19).ExtraBold().FontColor(Colors.White);
                badge.Item().Text($"{snapshot.DocumentNumberLabel}: {snapshot.InvoiceNumber}").FontSize(8.5f).FontColor(Color.FromHex(secondaryHex));
                badge.Item().Text($"{snapshot.DateLabel}: {snapshot.IssueDate:dd MMM yyyy}").FontSize(8.5f).FontColor(Color.FromHex(secondaryHex));
                if (!string.IsNullOrWhiteSpace(template.Terms.HeaderText))
                    badge.Item().PaddingTop(2).Text(template.Terms.HeaderText).FontSize(7.5f).FontColor(Colors.White);
            });

            h.RelativeItem(4).AlignRight().Column(comp =>
            {
                if (template.Layout.ShowLogo && HasRenderableLogo(template.Branding.LogoUrl))
                {
                    RenderLogoCenteredOrAligned(comp.Item().AlignRight(), template, Math.Clamp(template.Branding.LogoWidth, 48, 160), 48);
                    comp.Item().PaddingBottom(2);
                }

                var companyName = string.IsNullOrWhiteSpace(template.CompanyDetails.CompanyName) ? "Your Company Name" : template.CompanyDetails.CompanyName;
                comp.Item().AlignRight().Text(companyName).FontSize(12).Bold().FontColor(Color.FromHex(primaryHex));
                var address = FormatCompanyAddress(template.CompanyDetails);
                if (!string.IsNullOrWhiteSpace(address)) comp.Item().AlignRight().Text(address).FontSize(7.8f).FontColor(Color.FromHex("#4B5563"));
                if (template.Layout.ShowCompanyTaxId && !string.IsNullOrWhiteSpace(template.CompanyDetails.TaxId ?? template.CompanyDetails.RegistrationNumber))
                    comp.Item().AlignRight().Text($"GSTIN: {template.CompanyDetails.TaxId ?? template.CompanyDetails.RegistrationNumber}").FontSize(7.8f).FontColor(Color.FromHex("#374151"));
                var contact = FormatCompanyContact(template.CompanyDetails, showTaxId: false);
                if (!string.IsNullOrWhiteSpace(contact)) comp.Item().AlignRight().Text(contact).FontSize(7.8f).FontColor(Color.FromHex("#4B5563"));
            });
        });
    }

    private static void ComposeSidebarDocument(PageDescriptor page, InvoiceSnapshotDto snapshot, TemplateVersionDto template)
    {
        var primaryHex = NormalizeHex(template.Branding.PrimaryColor, "#172A46");
        var secondaryHex = NormalizeHex(template.Branding.SecondaryColor, "#F3EBD8");
        var accentHex = NormalizeHex(template.Branding.AccentColor, "#D97706");
        var fontFamily = ResolveSafeFont(template.Branding.FontFamily);

        page.Size(PageSizes.A4);
        page.Margin(0);
        page.PageColor(Colors.White);
        page.DefaultTextStyle(x => x.FontFamily(fontFamily).FontSize(9f).FontColor(Color.FromHex("#1F2937")));

        page.Content().Row(row =>
        {
            row.ConstantItem(188).Background(Color.FromHex(primaryHex)).PaddingTop(20).PaddingHorizontal(14).PaddingBottom(16).Column(sidebar =>
            {
                if (template.Layout.ShowLogo && HasRenderableLogo(template.Branding.LogoUrl))
                {
                    sidebar.Item().Background(Colors.White).CornerRadius(6).Padding(6).AlignCenter().Width(145).Height(44).Element(c =>
                    {
                        RenderLogoContainer(c.AlignCenter().AlignMiddle(), template.Branding.LogoUrl, 130, 34);
                    });
                    sidebar.Item().PaddingBottom(14);
                }

                sidebar.Item().Text("FROM").FontSize(7.5f).Bold().FontColor(Color.FromHex(secondaryHex));
                var companyName = string.IsNullOrWhiteSpace(template.CompanyDetails.CompanyName) ? "Your Company Name" : template.CompanyDetails.CompanyName;
                sidebar.Item().PaddingTop(3).Text(companyName).FontSize(10f).Bold().FontColor(Colors.White);
                var addr = FormatCompanyAddress(template.CompanyDetails);
                if (!string.IsNullOrWhiteSpace(addr)) sidebar.Item().PaddingTop(2).Text(addr).FontSize(7.5f).FontColor(Colors.White);
                if (template.Layout.ShowCompanyTaxId && !string.IsNullOrWhiteSpace(template.CompanyDetails.TaxId ?? template.CompanyDetails.RegistrationNumber))
                    sidebar.Item().PaddingTop(2).Text($"GSTIN: {template.CompanyDetails.TaxId ?? template.CompanyDetails.RegistrationNumber}").FontSize(7.5f).FontColor(Color.FromHex(secondaryHex));
                if (!string.IsNullOrWhiteSpace(template.CompanyDetails.Email)) sidebar.Item().PaddingTop(2).Text(template.CompanyDetails.Email).FontSize(7.5f).FontColor(Colors.White);
                if (!string.IsNullOrWhiteSpace(template.CompanyDetails.Phone)) sidebar.Item().Text(template.CompanyDetails.Phone).FontSize(7.5f).FontColor(Colors.White);

                sidebar.Item().PaddingTop(18).Text("BILL TO").FontSize(7.5f).Bold().FontColor(Color.FromHex(secondaryHex));
                sidebar.Item().PaddingTop(3).Text(snapshot.Customer.CustomerName).FontSize(10f).Bold().FontColor(Colors.White);
                if (!string.IsNullOrWhiteSpace(snapshot.Customer.BillingAddress)) sidebar.Item().PaddingTop(2).Text(snapshot.Customer.BillingAddress).FontSize(7.5f).FontColor(Colors.White);
                if (!string.IsNullOrWhiteSpace(snapshot.Customer.TaxId)) sidebar.Item().PaddingTop(2).Text($"Tax ID: {snapshot.Customer.TaxId}").FontSize(7.5f).FontColor(Color.FromHex(secondaryHex));
                if (!string.IsNullOrWhiteSpace(snapshot.Customer.Email)) sidebar.Item().PaddingTop(2).Text(snapshot.Customer.Email).FontSize(7.5f).FontColor(Colors.White);

                sidebar.Item().PaddingTop(18).Text("DETAILS").FontSize(7.5f).Bold().FontColor(Color.FromHex(secondaryHex));
                sidebar.Item().PaddingTop(4).Text($"{snapshot.DateLabel}: {snapshot.IssueDate:dd MMM yyyy}").FontSize(8f).FontColor(Colors.White);
                sidebar.Item().PaddingTop(2).Text($"{snapshot.DueDateLabel}: {snapshot.DueDate:dd MMM yyyy}").FontSize(8f).FontColor(Colors.White);
                sidebar.Item().PaddingTop(2).Text($"Currency: {snapshot.Currency}").FontSize(8f).FontColor(Colors.White);
                sidebar.Item().PaddingTop(2).Text($"Status: {snapshot.Status}").FontSize(8f).Bold().FontColor(Color.FromHex(accentHex));
            });

            row.RelativeItem().Padding(20).Column(main =>
            {
                main.Item().Row(h =>
                {
                    h.RelativeItem().Column(t =>
                    {
                        t.Item().Text(snapshot.DocumentTitle).FontSize(22).ExtraBold().FontColor(Color.FromHex(primaryHex));
                        t.Item().Text($"# {snapshot.InvoiceNumber}").FontSize(10).SemiBold().FontColor(Color.FromHex("#4B5563"));
                        if (!string.IsNullOrWhiteSpace(template.Terms.HeaderText))
                            t.Item().PaddingTop(2).Text(template.Terms.HeaderText).FontSize(8).FontColor(Color.FromHex(accentHex));
                        t.Item().PaddingTop(5).Width(60).Height(3).Background(Color.FromHex(accentHex));
                    });
                });

                main.Item().PaddingTop(14);
                ComposeItemsTable(main, snapshot, primaryHex, secondaryHex, accentHex, isCompact: false, isWave: false);
                ComposeBottomSection(main, snapshot, template, primaryHex, secondaryHex, accentHex, isCompact: false);

                if (!string.IsNullOrWhiteSpace(template.Terms.FooterNote))
                {
                    main.Item().PaddingTop(14).BorderTop(0.6f).BorderColor(Color.FromHex(secondaryHex)).PaddingTop(6)
                        .Text(template.Terms.FooterNote).FontSize(7.8f).FontColor(Color.FromHex("#6B7280"));
                }
            });
        });
    }

    private static void ComposeMetaSection(
        ColumnDescriptor col,
        InvoiceSnapshotDto snapshot,
        TemplateVersionDto template,
        string primaryHex,
        string secondaryHex,
        string accentHex,
        bool isCorner,
        bool isCompact)
    {
        var isQuotation = string.Equals(snapshot.DocumentType, "Quotation", StringComparison.OrdinalIgnoreCase);

        col.Item().PaddingBottom(isCompact ? 8 : 12).Row(r =>
        {
            r.RelativeItem(3).Background(Color.FromHex(secondaryHex)).BorderLeft(3).BorderColor(Color.FromHex(primaryHex)).Padding(8).Column(c =>
            {
                c.Item().Text("BILLED TO").FontSize(7.8f).Bold().FontColor(Color.FromHex(primaryHex));
                c.Item().PaddingTop(2).Text(snapshot.Customer.CustomerName).FontSize(10.5f).Bold().FontColor(Color.FromHex("#111827"));
                if (!string.IsNullOrWhiteSpace(snapshot.Customer.CustomerCode))
                    c.Item().Text($"Customer Code: {snapshot.Customer.CustomerCode}").FontSize(8f).FontColor(Color.FromHex("#4B5563"));
                if (!string.IsNullOrWhiteSpace(snapshot.Customer.BillingAddress))
                    c.Item().Text(snapshot.Customer.BillingAddress).FontSize(8f).FontColor(Color.FromHex("#4B5563"));
                if (!string.IsNullOrWhiteSpace(snapshot.Customer.TaxId))
                    c.Item().Text($"Tax / GSTIN: {snapshot.Customer.TaxId}").FontSize(8f).FontColor(Color.FromHex("#374151"));
                if (!string.IsNullOrWhiteSpace(snapshot.Customer.Email))
                    c.Item().Text($"Email: {snapshot.Customer.Email}").FontSize(8f).FontColor(Color.FromHex("#4B5563"));
                if (!string.IsNullOrWhiteSpace(snapshot.Customer.Phone))
                    c.Item().Text($"Phone: {snapshot.Customer.Phone}").FontSize(8f).FontColor(Color.FromHex("#4B5563"));
            });

            r.ConstantItem(14);

            if (isCorner)
            {
                r.ConstantItem(175).Background(Color.FromHex(primaryHex)).CornerRadius(6).Padding(10).Column(card =>
                {
                    card.Item().Text(isQuotation ? "QUOTATION TOTAL" : "BALANCE DUE").FontSize(8f).Bold().FontColor(Color.FromHex(secondaryHex));
                    var highlightAmount = isQuotation ? snapshot.GrandTotal : snapshot.BalanceDue;
                    card.Item().PaddingTop(2).Text(FormatMoney(highlightAmount, snapshot.CurrencySymbol)).FontSize(15).ExtraBold().FontColor(Colors.White);
                    card.Item().PaddingTop(2).Text($"{snapshot.DueDateLabel}: {snapshot.DueDate:dd MMM yyyy}").FontSize(8f).FontColor(Color.FromHex(secondaryHex));
                });
            }
            else
            {
                r.ConstantItem(185).Border(0.6f).BorderColor(Color.FromHex(secondaryHex)).Padding(8).Column(meta =>
                {
                    MetaRow(meta, $"{snapshot.DocumentNumberLabel}:", snapshot.InvoiceNumber, primaryHex);
                    MetaRow(meta, $"{snapshot.DateLabel}:", snapshot.IssueDate.ToString("dd MMM yyyy"), primaryHex);
                    MetaRow(meta, $"{snapshot.DueDateLabel}:", snapshot.DueDate.ToString("dd MMM yyyy"), primaryHex);
                    MetaRow(meta, "Currency:", snapshot.Currency, primaryHex);
                    if (!string.IsNullOrWhiteSpace(snapshot.Reference))
                        MetaRow(meta, "Reference:", snapshot.Reference, primaryHex);
                    MetaRow(meta, "Status:", snapshot.Status, accentHex);
                });
            }
        });
    }

    private static void ComposeItemsTable(
        ColumnDescriptor col,
        InvoiceSnapshotDto snapshot,
        string primaryHex,
        string secondaryHex,
        string accentHex,
        bool isCompact,
        bool isWave)
    {
        var sections = snapshot.Items.Count >= 0 ? null : (Dictionary<string, bool>?)null;
        _ = sections;

        col.Item().PaddingBottom(isCompact ? 8 : 12).Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(26);
                columns.RelativeColumn(3);
                columns.ConstantColumn(42);
                columns.ConstantColumn(68);
                columns.ConstantColumn(55);
                columns.ConstantColumn(44);
                columns.ConstantColumn(75);
            });

            table.Header(h =>
            {
                IContainer HeaderCell(IContainer c) => isWave
                    ? c.BorderBottom(1.5f).BorderColor(Color.FromHex(primaryHex)).PaddingVertical(5).PaddingHorizontal(4).DefaultTextStyle(s => s.FontSize(8f).Bold().FontColor(Color.FromHex(primaryHex)))
                    : c.Background(Color.FromHex(primaryHex)).PaddingVertical(isCompact ? 4 : 5.5f).PaddingHorizontal(4).DefaultTextStyle(s => s.FontSize(8f).Bold().FontColor(Colors.White));

                h.Cell().Element(HeaderCell).Text("#");
                h.Cell().Element(HeaderCell).Text("Item & Description");
                h.Cell().Element(HeaderCell).AlignCenter().Text("Qty");
                h.Cell().Element(HeaderCell).AlignRight().Text("Rate");
                h.Cell().Element(HeaderCell).AlignRight().Text("Disc");
                h.Cell().Element(HeaderCell).AlignRight().Text("Tax %");
                h.Cell().Element(HeaderCell).AlignRight().Text("Amount");
            });

            var idx = 1;
            foreach (var item in snapshot.Items)
            {
                var bg = idx % 2 == 0 ? "#F9FAFB" : "#FFFFFF";
                IContainer RowCell(IContainer c) => c.Background(Color.FromHex(bg)).BorderBottom(0.5f).BorderColor(Color.FromHex("#E5E7EB")).PaddingVertical(isCompact ? 3.5f : 5f).PaddingHorizontal(4);

                table.Cell().Element(RowCell).Text(idx.ToString()).FontSize(8.2f);
                table.Cell().Element(RowCell).Column(dc =>
                {
                    dc.Item().Text(item.ItemName).FontSize(8.5f).Bold().FontColor(Color.FromHex("#111827"));
                    if (!string.IsNullOrWhiteSpace(item.Description) && !string.Equals(item.ItemName, item.Description, StringComparison.Ordinal))
                        dc.Item().Text(item.Description).FontSize(7.5f).FontColor(Color.FromHex("#6B7280"));
                    if (!string.IsNullOrWhiteSpace(item.HsnSacCode))
                        dc.Item().Text($"HSN/SAC: {item.HsnSacCode}").FontSize(7f).FontColor(Color.FromHex("#6B7280"));
                });
                table.Cell().Element(RowCell).AlignCenter().Text(item.Quantity.ToString("0.##")).FontSize(8.2f);
                table.Cell().Element(RowCell).AlignRight().Text(FormatMoney(item.UnitPrice, snapshot.CurrencySymbol)).FontSize(8.2f);
                table.Cell().Element(RowCell).AlignRight().Text(item.DiscountAmount > 0 ? FormatMoney(item.DiscountAmount, snapshot.CurrencySymbol) : "-").FontSize(8.2f);
                table.Cell().Element(RowCell).AlignRight().Text($"{item.TaxRatePercent:0.##}%").FontSize(8.2f);
                table.Cell().Element(RowCell).AlignRight().Text(FormatMoney(item.LineTotal, snapshot.CurrencySymbol)).FontSize(8.5f).Bold().FontColor(Color.FromHex(primaryHex));
                idx++;
            }
        });
    }

    private static void ComposeBottomSection(
        ColumnDescriptor col,
        InvoiceSnapshotDto snapshot,
        TemplateVersionDto template,
        string primaryHex,
        string secondaryHex,
        string accentHex,
        bool isCompact)
    {
        var isQuotation = string.Equals(snapshot.DocumentType, "Quotation", StringComparison.OrdinalIgnoreCase);

        col.Item().Row(row =>
        {
            // Left: Payment / Bank / Notes / Terms
            row.RelativeItem(3).Column(left =>
            {
                var pay = template.PaymentInstructions;
                var hasBankOrPay = template.Layout.ShowBankDetails && template.Layout.ShowPaymentInstructions &&
                    (!string.IsNullOrWhiteSpace(pay.BankName) || !string.IsNullOrWhiteSpace(pay.AccountNumber)
                     || !string.IsNullOrWhiteSpace(pay.UpiId) || !string.IsNullOrWhiteSpace(pay.BankDetails)
                     || !string.IsNullOrWhiteSpace(pay.PaymentNotes));

                if (!isQuotation && hasBankOrPay)
                {
                    left.Item().Text("PAYMENT & BANK DETAILS").FontSize(8f).Bold().FontColor(Color.FromHex(primaryHex));
                    left.Item().PaddingTop(3).Background(Color.FromHex(secondaryHex)).Border(0.5f).BorderColor(Color.FromHex("#E5E7EB")).CornerRadius(4).Padding(7).Row(payRow =>
                    {
                        payRow.RelativeItem().Column(b =>
                        {
                            if (!string.IsNullOrWhiteSpace(pay.BankName)) b.Item().Text($"Bank: {pay.BankName}").FontSize(7.8f);
                            if (!string.IsNullOrWhiteSpace(pay.AccountHolderName)) b.Item().Text($"Account Holder: {pay.AccountHolderName}").FontSize(7.8f);
                            if (!string.IsNullOrWhiteSpace(pay.AccountNumber)) b.Item().Text($"Account #: {pay.AccountNumber}").FontSize(7.8f).Bold();
                            if (!string.IsNullOrWhiteSpace(pay.IfscCode)) b.Item().Text($"IFSC: {pay.IfscCode}").FontSize(7.8f);
                            if (!string.IsNullOrWhiteSpace(pay.UpiId)) b.Item().Text($"UPI ID: {pay.UpiId}").FontSize(7.8f);
                            if (!string.IsNullOrWhiteSpace(pay.PaymentNotes)) b.Item().PaddingTop(2).Text(pay.PaymentNotes).FontSize(7.5f).Italic();
                            if (!string.IsNullOrWhiteSpace(pay.BankDetails) && string.IsNullOrWhiteSpace(pay.BankName))
                                b.Item().Text(pay.BankDetails).FontSize(7.5f);

                            if (snapshot.IncludePayOnlineLink)
                            {
                                var baseUrl = AppUrlResolver.GetFrontendBaseUrl();
                                var payOnlineUrl = snapshot.TenantId.HasValue
                                    ? $"{baseUrl}/pay/{snapshot.InvoiceId}?tenantId={snapshot.TenantId.Value}"
                                    : $"{baseUrl}/pay/{snapshot.InvoiceId}";
                                b.Item().PaddingTop(3).Hyperlink(payOnlineUrl).Text("Click Here to Pay Online").FontSize(7.8f).Bold().FontColor(Color.FromHex(accentHex)).Underline();
                            }
                        });

                        if (!string.IsNullOrWhiteSpace(pay.UpiId))
                        {
                            try
                            {
                                var amount = snapshot.BalanceDue > 0 ? snapshot.BalanceDue : snapshot.GrandTotal;
                                var upiPayload = $"upi://pay?pa={pay.UpiId}&pn=IBMS&am={amount:F2}&cu=INR&tn=Invoice_{snapshot.InvoiceNumber}";
                                using var qrGen = new QRCodeGenerator();
                                using var qrData = qrGen.CreateQrCode(upiPayload, QRCodeGenerator.ECCLevel.Q);
                                using var qrCode = new PngByteQRCode(qrData);
                                var qrBytes = qrCode.GetGraphic(2);

                                payRow.ConstantItem(56).AlignRight().Column(q =>
                                {
                                    q.Item().Width(50).Height(50).Image(qrBytes);
                                    q.Item().AlignCenter().Text("Scan to Pay").FontSize(6f).FontColor(Color.FromHex("#4B5563"));
                                });
                            }
                            catch { }
                        }
                    });
                }

                if (!string.IsNullOrWhiteSpace(snapshot.Notes))
                {
                    left.Item().PaddingTop(8).Text("NOTES").FontSize(8f).Bold().FontColor(Color.FromHex(primaryHex));
                    left.Item().PaddingTop(2).Text(snapshot.Notes).FontSize(7.8f).FontColor(Color.FromHex("#374151"));
                }

                var termsText = !string.IsNullOrWhiteSpace(snapshot.TermsAndConditions)
                    ? snapshot.TermsAndConditions
                    : template.Terms.TermsAndConditions;

                if (template.Layout.ShowTermsAndConditions && !string.IsNullOrWhiteSpace(termsText))
                {
                    left.Item().PaddingTop(8).Text("TERMS & CONDITIONS").FontSize(8f).Bold().FontColor(Color.FromHex(primaryHex));
                    left.Item().PaddingTop(2).Text(termsText).FontSize(7.5f).FontColor(Color.FromHex("#4B5563"));
                }
            });

            row.ConstantItem(16);

            // Right: Totals + Amount in Words + Authorized Signature
            row.RelativeItem(2).Column(right =>
            {
                right.Item().Background(Color.FromHex(secondaryHex)).Border(0.6f).BorderColor(Color.FromHex("#E5E7EB")).CornerRadius(4).Padding(8).Column(tot =>
                {
                    TotalRow(tot, "Subtotal", FormatMoney(snapshot.Subtotal, snapshot.CurrencySymbol, snapshot.Currency));
                    if (snapshot.TotalDiscount > 0)
                        TotalRow(tot, "Discount", $"-{FormatMoney(snapshot.TotalDiscount, snapshot.CurrencySymbol, snapshot.Currency)}", "#DC2626");

                    if (template.Layout.ShowTaxBreakdown && snapshot.TaxBreakdowns.Count > 0)
                    {
                        foreach (var tax in snapshot.TaxBreakdowns)
                            TotalRow(tot, $"{tax.TaxName} ({tax.RatePercent:0.##}%)", FormatMoney(tax.TaxAmount, snapshot.CurrencySymbol, snapshot.Currency));
                    }
                    else if (snapshot.TotalTax > 0)
                    {
                        TotalRow(tot, "Tax", FormatMoney(snapshot.TotalTax, snapshot.CurrencySymbol, snapshot.Currency));
                    }

                    foreach (var charge in snapshot.AdditionalCharges)
                        TotalRow(tot, charge.ChargeName, FormatMoney(charge.Amount, snapshot.CurrencySymbol, snapshot.Currency));

                    tot.Item().PaddingTop(4).Background(Color.FromHex(primaryHex)).CornerRadius(3).PaddingVertical(5).PaddingHorizontal(7).Row(r =>
                    {
                        r.RelativeItem().Text(isQuotation ? "Total Payable" : "Grand Total").FontSize(9.5f).Bold().FontColor(Colors.White);
                        r.ConstantItem(92).AlignRight().Text(FormatMoney(snapshot.GrandTotal, snapshot.CurrencySymbol, snapshot.Currency)).FontSize(10f).Bold().FontColor(Colors.White);
                    });

                    if (!string.Equals(snapshot.BaseCurrencyCode, snapshot.Currency, StringComparison.OrdinalIgnoreCase) && snapshot.ExchangeRate > 0m)
                    {
                        TotalRow(tot, $"Rate (1 {snapshot.BaseCurrencyCode})", $"{snapshot.ExchangeRate:0.######} {snapshot.Currency}");
                        if (snapshot.OriginalGrandTotal.HasValue && snapshot.OriginalGrandTotal.Value > 0m)
                        {
                            TotalRow(tot, $"Base ({snapshot.BaseCurrencyCode})", FormatMoney(snapshot.OriginalGrandTotal.Value, CurrencyCatalog.GetSymbol(snapshot.BaseCurrencyCode), snapshot.BaseCurrencyCode));
                        }
                    }

                    if (!isQuotation && (snapshot.AmountPaid > 0 || snapshot.BalanceDue != snapshot.GrandTotal))
                    {
                        TotalRow(tot, "Amount Paid", FormatMoney(snapshot.AmountPaid, snapshot.CurrencySymbol), "#166534");
                        TotalRow(tot, "Balance Due", FormatMoney(snapshot.BalanceDue, snapshot.CurrencySymbol), accentHex);
                    }

                    tot.Item().PaddingTop(5).Text("Amount in Words:").FontSize(7.2f).Bold().FontColor(Color.FromHex(primaryHex));
                    tot.Item().Text(FormatAmountInWords(snapshot.GrandTotal, snapshot.Currency)).FontSize(7.2f).Italic().FontColor(Color.FromHex("#374151"));
                });

                if (template.Branding.ShowAuthorizedSignature &&
                    (!string.IsNullOrWhiteSpace(template.Branding.AuthorizedSignatureName) || HasRenderableLogo(template.Branding.AuthorizedSignatureUrl)))
                {
                    right.Item().PaddingTop(14).Border(0.5f).BorderColor(Color.FromHex("#E5E7EB")).Padding(8).Column(sigCol =>
                    {
                        var company = string.IsNullOrWhiteSpace(template.CompanyDetails.CompanyName) ? "Authorized Signatory" : template.CompanyDetails.CompanyName;
                        sigCol.Item().AlignCenter().Text($"For {company}").FontSize(7.8f).Bold().FontColor(Color.FromHex(primaryHex));
                        if (HasRenderableLogo(template.Branding.AuthorizedSignatureUrl))
                        {
                            sigCol.Item().PaddingVertical(4).AlignCenter().Width(110).Height(34).Element(c =>
                                RenderLogoContainer(c.AlignCenter().AlignMiddle(), template.Branding.AuthorizedSignatureUrl, 110, 34));
                        }
                        else
                        {
                            sigCol.Item().Height(28);
                        }
                        sigCol.Item().LineHorizontal(0.6f).LineColor(Color.FromHex("#9CA3AF"));
                        sigCol.Item().PaddingTop(2).AlignCenter().Text(
                            !string.IsNullOrWhiteSpace(template.Branding.AuthorizedSignatureName)
                                ? template.Branding.AuthorizedSignatureName
                                : "Authorized Signatory").FontSize(7.5f).FontColor(Color.FromHex("#4B5563"));
                    });
                }
            });
        });
    }

    public static bool HasRenderableLogo(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        return url.Equals("/template-assets/pirnav.png", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase);
    }

    private static void RenderLogoCenteredOrAligned(IContainer container, TemplateVersionDto template, int width, int height)
    {
        RenderLogoContainer(container, template.Branding.LogoUrl, width, height);
    }

    private static void RenderLogoContainer(IContainer container, string? logoUrl, int width, int height)
    {
        if (string.IsNullOrWhiteSpace(logoUrl)) return;

        if (logoUrl.Equals("/template-assets/pirnav.png", StringComparison.OrdinalIgnoreCase))
        {
            using var stream = typeof(QuestPdfCustomizableRenderer).Assembly
                .GetManifestResourceStream("Billing.Infrastructure.Assets.pirnav.png");
            if (stream == null) return;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            container.Width(width).Height(height).Image(ms.ToArray()).FitArea();
            return;
        }

        const string base64Marker = ";base64,";
        var idx = logoUrl.IndexOf(base64Marker, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return;

        try
        {
            var rawBytes = Convert.FromBase64String(logoUrl[(idx + base64Marker.Length)..]);
            if (logoUrl.StartsWith("data:image/svg+xml", StringComparison.OrdinalIgnoreCase))
            {
                var svgText = Encoding.UTF8.GetString(rawBytes);
                container.Width(width).Height(height).Svg(svgText);
            }
            else
            {
                container.Width(width).Height(height).Image(rawBytes).FitArea();
            }
        }
        catch
        {
            // Ignore malformed data URIs cleanly
        }
    }

    private static void MetaRow(ColumnDescriptor col, string label, string value, string valueHex)
    {
        col.Item().PaddingVertical(1.5f).Row(r =>
        {
            r.RelativeItem().Text(label).FontSize(7.8f).FontColor(Color.FromHex("#6B7280"));
            r.ConstantItem(92).AlignRight().Text(value).FontSize(8f).Bold().FontColor(Color.FromHex(valueHex));
        });
    }

    private static void TotalRow(ColumnDescriptor col, string label, string value, string? colorHex = null)
    {
        col.Item().PaddingVertical(1.5f).Row(r =>
        {
            r.RelativeItem().Text(label).FontSize(8.2f).FontColor(Color.FromHex("#4B5563"));
            r.ConstantItem(92).AlignRight().Text(value).FontSize(8.2f).SemiBold().FontColor(Color.FromHex(colorHex ?? "#111827"));
        });
    }

    private static string NormalizeDesign(string? design)
    {
        if (string.IsNullOrWhiteSpace(design)) return "GalleryStandard";
        if (string.Equals(design, "WaveClean", StringComparison.OrdinalIgnoreCase) || string.Equals(design, "Wave", StringComparison.OrdinalIgnoreCase))
            return "GalleryWave";
        if (string.Equals(design, "Corner", StringComparison.OrdinalIgnoreCase))
            return "GalleryCorner";
        return design;
    }

    private static string NormalizeHex(string? hex, string fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var clean = hex.Trim();
        if (!clean.StartsWith('#')) clean = "#" + clean;
        return clean.Length is 4 or 7 or 9 ? clean : fallback;
    }

    private static string ResolveSafeFont(string? requested)
    {
        if (string.IsNullOrWhiteSpace(requested)) return "Segoe UI";
        return requested.Trim() switch
        {
            "Arial" => "Arial",
            "Calibri" => "Calibri",
            "Georgia" => "Georgia",
            "Times New Roman" => "Times New Roman",
            "Cambria" => "Cambria",
            "Verdana" => "Verdana",
            "Trebuchet MS" => "Trebuchet MS",
            _ => "Segoe UI"
        };
    }

    private static string FormatCompanyAddress(CompanyDetailsConfigDto company)
    {
        var parts = new[] { company.AddressLine1, company.AddressLine2, company.City, company.State, company.PostalCode, company.Country }
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!.Trim());
        return string.Join(", ", parts);
    }

    private static string FormatCompanyContact(CompanyDetailsConfigDto company, bool showTaxId)
    {
        var items = new List<string>();
        if (!string.IsNullOrWhiteSpace(company.Email)) items.Add($"Email: {company.Email.Trim()}");
        if (!string.IsNullOrWhiteSpace(company.Phone)) items.Add($"Phone: {company.Phone.Trim()}");
        if (showTaxId && !string.IsNullOrWhiteSpace(company.TaxId ?? company.RegistrationNumber))
            items.Add($"GSTIN: {(company.TaxId ?? company.RegistrationNumber)!.Trim()}");
        return string.Join(" | ", items);
    }

    private static string FormatMoney(decimal amount, string symbol, string currency = "INR")
    {
        var decimals = CurrencyCatalog.GetDecimalPlaces(currency);
        return $"{symbol} {amount.ToString($"N{decimals}")}";
    }

    private static string FormatAmountInWords(decimal amount, string currency)
    {
        var decimals = CurrencyCatalog.GetDecimalPlaces(currency);
        var normalized = Math.Round(Math.Max(0m, amount), decimals, MidpointRounding.AwayFromZero);
        var whole = decimal.ToInt64(decimal.Truncate(normalized));
        var scale = decimals == 0 ? 1m : (decimals == 3 ? 1000m : 100m);
        var fraction = decimals == 0 ? 0 : decimal.ToInt64(decimal.Round((normalized - whole) * scale, 0, MidpointRounding.AwayFromZero));
        if (decimals > 0 && fraction >= (long)scale) { whole += 1; fraction -= (long)scale; }

        var isInr = string.Equals(currency, "INR", StringComparison.OrdinalIgnoreCase);
        var prefix = isInr ? "Rupees" : currency;
        var fractionLabel = isInr ? "Paise" : (decimals == 3 ? "Fils" : "Cents");

        return fraction > 0
            ? $"{prefix} {IndianNumberWords(whole)} and {IndianNumberWords(fraction)} {fractionLabel} Only"
            : $"{prefix} {IndianNumberWords(whole)} Only";
    }

    private static string IndianNumberWords(long value)
    {
        if (value == 0) return "Zero";
        var words = new[] { "", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen" };
        var tens = new[] { "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety" };
        string BelowThousand(long n) => n < 20 ? words[n] : n < 100 ? tens[n / 10] + (n % 10 > 0 ? " " + words[n % 10] : "") : words[n / 100] + " Hundred" + (n % 100 > 0 ? " " + BelowThousand(n % 100) : "");
        string Join(long n, long d, string u) => IndianNumberWords(n / d) + " " + u + (n % d > 0 ? " " + IndianNumberWords(n % d) : "");
        return value >= 10_000_000 ? Join(value, 10_000_000, "Crore") : value >= 100_000 ? Join(value, 100_000, "Lakh") : value >= 1_000 ? Join(value, 1_000, "Thousand") : BelowThousand(value);
    }
}

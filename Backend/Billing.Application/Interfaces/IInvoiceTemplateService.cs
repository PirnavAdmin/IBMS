using Billing.Contracts;
using Billing.Contracts.InvoiceTemplate;

namespace Billing.Application.Interfaces;

public interface IInvoiceTemplateService
{
    Task<PagedResult<InvoiceTemplateDto>> GetTemplatesAsync(TemplateFilterRequest filter, int tenantId, CancellationToken ct = default);

    Task<InvoiceTemplateDto> GetTemplateByIdAsync(int id, int tenantId, CancellationToken ct = default);

    Task<InvoiceTemplateDto> CreateTemplateAsync(CreateTemplateRequest request, int tenantId, string user, CancellationToken ct = default);

    Task<InvoiceTemplateDto> UpdateTemplateAsync(int id, UpdateTemplateRequest request, int tenantId, string user, CancellationToken ct = default);

    Task<InvoiceTemplateDto> DuplicateTemplateAsync(int id, DuplicateTemplateRequest request, int tenantId, string user, CancellationToken ct = default);

    Task<InvoiceTemplateDto> ActivateTemplateAsync(int id, int? versionNumber, int tenantId, string user, CancellationToken ct = default);

    Task<InvoiceTemplateDto> SetDefaultTemplateAsync(int id, int tenantId, string user, CancellationToken ct = default);

    Task<InvoiceTemplateDto> DeactivateTemplateAsync(int id, int tenantId, string user, CancellationToken ct = default);

    Task<List<TemplateVersionDto>> GetTemplateVersionsAsync(int templateId, int tenantId, CancellationToken ct = default);

    Task<bool> DeleteTemplateAsync(int id, int tenantId, string user, CancellationToken ct = default);

    Task<byte[]> GeneratePreviewPdfAsync(TemplatePreviewRequest request, int tenantId, CancellationToken ct = default);

    Task<InvoicePdfResponse> GenerateInvoicePdfAsync(GenerateInvoicePdfRequest request, int tenantId, string user, CancellationToken ct = default);

    Task<(byte[] FileBytes, string FileName, string ContentType)> GetInvoicePdfAsync(int invoiceId, int tenantId, CancellationToken ct = default);

    Task<(byte[] FileBytes, string FileName, string ContentType)> GetInvoicePdfAsync(int invoiceId, int tenantId, bool forceRegenerate, CancellationToken ct = default);

    Task<List<TemplateAuditLogDto>> GetAuditLogsAsync(int? templateId, int tenantId, CancellationToken ct = default);

    Task<CompanyBrandingDto> GetCompanyBrandingAsync(int tenantId, CancellationToken ct = default);

    Task<PublicAppBrandingDto> GetPublicAppBrandingAsync(int? tenantId, CancellationToken ct = default);

    Task<CompanyBrandingDto> UpdateCompanyBrandingAsync(UpdateCompanyBrandingRequest request, int tenantId, string user, CancellationToken ct = default);

    Task<TenantTemplateSelectionsDto> GetTemplateSelectionsAsync(int tenantId, CancellationToken ct = default);

    Task<TenantTemplateSelectionsDto> SelectTemplateForDocumentAsync(SelectDocumentTemplateRequest request, int tenantId, string user, CancellationToken ct = default);

    Task<byte[]> GetQuotationPdfBytesAsync(Billing.Domain.Entities.Quotation quotation, int tenantId, bool freezeIfIssued = false, CancellationToken ct = default);
}

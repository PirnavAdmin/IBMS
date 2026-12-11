using Billing.Contracts;
using Billing.Contracts.Customer;

namespace Billing.Application.Interfaces;

public interface ICustomerInvitationService
{
    Task<ApiResponse<CustomerInvitationDto>> CreateInvitationAsync(
        CreateCustomerInvitationRequest request,
        int tenantId,
        int? createdByUserId);

    Task<ApiResponse<PagedResult<CustomerInvitationDto>>> GetInvitationsAsync(
        int tenantId,
        CustomerInvitationQueryParameters query);

    Task<ApiResponse<CustomerInvitationDto>> ResendInvitationAsync(
        int invitationId,
        int tenantId);

    Task<ApiResponse<CustomerInvitationDto>> RevokeInvitationAsync(
        int invitationId,
        int tenantId);

    Task<ApiResponse<CustomerInvitationValidationDto>> ValidateInvitationAsync(string token);

    Task<ApiResponse<AcceptCustomerInvitationResultDto>> AcceptInvitationAsync(
        string token,
        AcceptCustomerInvitationRequest request);
}

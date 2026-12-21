using MediatR;
using Service.DataTransferObjects.Responses;

namespace Service.DataTransferObjects.Requests;

/// Yönetim panelinin sayıları (bkz. AdminDashboardController).
public class GetAdminDashboardRequest : IRequest<AdminDashboardResponse>
{
}

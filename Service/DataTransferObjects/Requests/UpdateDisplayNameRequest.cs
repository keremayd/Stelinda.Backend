using MediatR;
using Service.DataTransferObjects.Responses;

namespace Service.DataTransferObjects.Requests;

/// <summary>Görünen adı değiştirir (bkz. <c>DisplayNameRules</c>).</summary>
public class UpdateDisplayNameRequest : IRequest<UpdateDisplayNameResponse>
{
    public string UserId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
}

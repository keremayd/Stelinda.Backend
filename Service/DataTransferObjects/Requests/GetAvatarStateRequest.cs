using MediatR;
using Service.DataTransferObjects.Responses;

namespace Service.DataTransferObjects.Requests;

/// <summary>Kullanıcının gösterilen profil resmi ve avatar seçimine dair durumu.</summary>
public class GetAvatarStateRequest : IRequest<AvatarStateResponse>
{
    public string UserId { get; set; } = string.Empty;
}

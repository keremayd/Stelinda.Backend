using MediatR;
using Service.DataTransferObjects.Responses;

namespace Service.DataTransferObjects.Requests;

/// <summary>Profil resmini hazır avatarlardan biri yapar (bkz. <c>AvatarCatalog</c>).</summary>
public class SetAvatarRequest : IRequest<SetAvatarResponse>
{
    public string UserId { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
}

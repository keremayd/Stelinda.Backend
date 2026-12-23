namespace Service.DataTransferObjects.Responses;

/// <summary>Avatar seçim penceresi: seçilebilenler ve şu anki profil resmi.</summary>
public class AvatarListResponse
{
    /// <summary>Şu an gösterilen nesne (premium, seçilen ya da varsayılan avatar).</summary>
    public string CurrentKey { get; set; } = string.Empty;

    /// <summary>Premium sürüyor mu; değilse premium avatarlar kilitli görünür.</summary>
    public bool IsPremiumUser { get; set; }

    public List<AvatarItemResponse> Items { get; set; } = new();
}

public class AvatarItemResponse
{
    public string Key { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;

    /// <summary>Premium üyelere özel avatar.</summary>
    public bool Premium { get; set; }
}

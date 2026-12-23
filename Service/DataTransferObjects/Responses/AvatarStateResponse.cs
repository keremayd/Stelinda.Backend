namespace Service.DataTransferObjects.Responses;

public class AvatarStateResponse
{
    /// <summary>Gösterilen nesne: premium avatar, seçilen ya da varsayılan avatar.</summary>
    public string CurrentKey { get; set; } = string.Empty;

    /// <summary>Premium sürüyor mu; premium avatarlar yalnız o zaman seçilebilir.</summary>
    public bool IsPremiumUser { get; set; }
}

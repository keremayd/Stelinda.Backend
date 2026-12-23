using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Postgres.Models;

/// <summary>
/// Premium üyenin seçtiği premium avatar (22 Ara 2026). Ücretsiz avatar ya da
/// fotoğraf <c>profilephoto</c> kolonunda kalır; premium seçim ayrı tutulur ki
/// premium bitince kullanıcı kendiliğinden önceki ücretsiz seçimine dönsün
/// (kullanıcı kararı) ve yenilenince premium avatar geri gelsin. Satır yalnız
/// premium avatar seçiliyken var; ücretsiz avatar ya da fotoğraf seçilince
/// silinir. Hesap silinince satır da gider (<c>AspNetUsers</c>'a CASCADE).
/// </summary>
[Table("user_avatar")]
public class UserAvatar
{
    [Key]
    [Column("user_id")]
    public string UserId { get; set; } = string.Empty;

    /// <summary>Premium avatarın nesne anahtarı; bkz. <c>AvatarCatalog.PremiumKeys</c>.</summary>
    [Column("premium_avatar")]
    public string PremiumAvatar { get; set; } = string.Empty;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; }
}

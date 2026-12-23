using System.Security.Cryptography;
using System.Text;

namespace Service.Helpers;

/// <summary>
/// Profil resimleri ("kozmos hayvanları", 22 Ara 2026). Görseller profil
/// kovasında, <see cref="Prefix"/> altında; kullanıcının <c>profilephoto</c>
/// kolonu seçilen ücretsiz avatarın nesne anahtarını tutar.
///
/// Profil resmi 23 Ara 2026'dan beri yalnız avatar (kullanıcı kararı):
/// fotoğraf yükleme ve Google fotoğrafının kopyalanması kalktı, çünkü premium
/// avatarın ekran görüntüsü fotoğraf diye yüklenebiliyordu. Kolonda eski bir
/// fotoğraf anahtarı kalmışsa gösterilmez.
///
/// Seçimi olmayan kullanıcıya (kolon boş ya da eski fotoğraf) kimliğinden
/// türeyen sabit bir avatar düşer (<see cref="DefaultFor"/>): kayıtta ya da
/// eski hesaplar için veritabanına bir şey yazılmaz, her istekte aynı sonuç.
/// </summary>
public static class AvatarCatalog
{
    public const string Prefix = "avatars/";

    /// <summary>
    /// Ücretsiz avatarlar, seçim penceresindeki sırayla. Sıra
    /// <see cref="DefaultFor"/>'un sonucunu belirler: yeni avatar listenin
    /// sonuna eklenir, var olanların yeri değişmez (yoksa seçim yapmamış
    /// kullanıcıların avatarı değişir).
    /// </summary>
    public static readonly IReadOnlyList<string> FreeKeys = new[]
    {
        "avatars/v1/fox.webp",
        "avatars/v1/owl.webp",
        "avatars/v1/frog.webp",
        "avatars/v1/bear.webp",
        "avatars/v1/lion.webp",
        "avatars/v1/penguin.webp",
        "avatars/v1/axolotl.webp",
        "avatars/v1/dino.webp",
        "avatars/v1/panda.webp",
        "avatars/v1/cat.webp",
        "avatars/v1/rabbit.webp",
        "avatars/v1/raccoon.webp",
    };

    /// <summary>
    /// Premium üyelere özel avatarlar (23 Ara 2026): gerçek hayvanlar, her
    /// biri kendi temasında (kıyafet + imza aksesuar), zemini premium
    /// biletin koyulaşmış gökkuşağı (resmin içinde). Varsayılan olarak hiç
    /// kimseye düşmez. Görselleri kovaya yüklenmeden listeye eklenmez.
    /// </summary>
    public static readonly IReadOnlyList<string> PremiumKeys = new[]
    {
        "avatars/v1/tiger.webp",
        "avatars/v1/koala.webp",
        "avatars/v1/dog.webp",
        "avatars/v1/polarbear.webp",
    };

    /// <summary>Kaç tane varsayılan avatar arasından seçildiği; yalnız ilk 12.</summary>
    private const int DefaultPoolSize = 12;

    public static bool IsAvatar(string? key) =>
        !string.IsNullOrEmpty(key) && key.StartsWith(Prefix, StringComparison.Ordinal);

    public static bool IsFree(string? key) => key is not null && FreeKeys.Contains(key);

    public static bool IsPremium(string? key) => key is not null && PremiumKeys.Contains(key);

    /// <summary>
    /// Kullanıcı kimliğinden sabit bir avatar. <c>string.GetHashCode</c>
    /// her süreçte farklı sonuç verdiği için SHA-256 kullanılır.
    /// </summary>
    public static string DefaultFor(string userId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(userId));
        var index = BitConverter.ToUInt32(hash, 0) % DefaultPoolSize;
        return FreeKeys[(int)index];
    }

    /// <summary>
    /// Gösterilecek nesne: seçilen ücretsiz avatar, yoksa varsayılan avatar.
    /// Kolondaki eski fotoğraf anahtarı ya da listeden çıkmış avatar
    /// gösterilmez.
    /// </summary>
    public static string KeyFor(string? profilePhoto, string userId) =>
        IsFree(profilePhoto) ? profilePhoto! : DefaultFor(userId);

    /// <summary>
    /// Gösterilecek nesne, premium dahil: premium sürüyorsa ve premium avatar
    /// seçildiyse o; değilse <see cref="KeyFor"/>. Premium bitince önceki
    /// ücretsiz seçim kendiliğinden geri gelir.
    /// </summary>
    public static string KeyFor(string? profilePhoto, string? activePremiumAvatar, string userId) =>
        IsPremium(activePremiumAvatar) ? activePremiumAvatar! : KeyFor(profilePhoto, userId);
}

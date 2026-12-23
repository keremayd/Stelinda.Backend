using Postgres.Models;
using Service.DataTransferObjects.Responses.Profile;

namespace Service.DataTransferObjects.Responses;

public class GetScoreWithLivesByIdResponse
{
    public string UserId { get; set; } = string.Empty;
    public string UserNickname { get; set; } = string.Empty;

    /// <summary>
    /// Görünen ad. Uygulama açılışta cihazdaki kopyayı bununla tazeler: ad
    /// başka cihazda değişmiş ya da eski oturumda "Ad Soyad" kalmış olabilir.
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Profil resminin nesne anahtarı: seçilen ya da varsayılan avatar
    /// (<c>AvatarCatalog</c>; 23 Ara 2026'dan beri fotoğraf yok). Uygulama cihazdaki kopyayı
    /// anahtar değişince tazeler (başka cihazda değişmiş, ya da hesap
    /// avatarlardan önce açılmış olabilir).
    /// </summary>
    public string ProfilePhotoKey { get; set; } = string.Empty;

    /// <summary>
    /// Gösterilen resim premium avatar mı (premium sürüyor ve seçili). Yanıta
    /// yazılmaz; avatar penceresi için sunucu içinde.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasPremiumAvatar { get; set; }

    /// <summary>Profil resminin imzalı adresi.</summary>
    public string ProfilePhotoUrl { get; set; } = string.Empty;

    /// <summary>
    /// Eski zorluk termostatı. 4 Kas 2026'dan beri hiçbir şeyi belirlemiyor ve
    /// oynatılmıyor (içerik Karty Yolu üniteleriyle açılıyor); alan istemci
    /// modelleri kırılmasın diye duruyor. Kullanıcıya gösterilmez.
    /// </summary>
    public int Score { get; set; }

    /// <summary>İlerleme sayacı; yalnızca artar. Kullanıcıya gösterilen sayı.</summary>
    public int Experience { get; set; }

    public int Lives { get; set; }

    /// <summary>Bilet tavanı; premium ileride bunu kullanıcı bazında yükseltecek.</summary>
    public int MaxLives { get; set; }

    /// <summary>
    /// Sıradaki biletin geleceği an. Tavandayken null — beklenen bir şey yok.
    /// Bilet bitti ekranındaki geri sayım bunu kullanır.
    /// </summary>
    public DateTime? NextTicketAt { get; set; }

    /// <summary>
    /// Bir biletin yenilenme süresi, dakika (<c>LivesRules.RegenInterval</c>).
    /// Tavandayken geri sayım yok; bilet penceresi kuralı bununla söyler:
    /// "Bilet harcayınca her 4 saatte 1 yenilenir."
    /// </summary>
    public int TicketRegenMinutes { get; set; }

    public LeagueProgressResponse? League { get; set; }

    /// <summary>Ana ekranın üst şeridi için: günlük seri ve elde kalan koruma.</summary>
    public int Streak { get; set; }

    /// <summary>Geçmişte ulaşılan en uzun seri; ana ekran sahne seçimi için.</summary>
    public int LongestStreak { get; set; }

    public int FreezeCount { get; set; }

    /// <summary>
    /// Bugün gerçekten oynandı mı. Ana ekrandaki seri şeridinin ana sinyali;
    /// seri sayısı tek başına bugünün kurtarılıp kurtarılmadığını söylemiyor.
    ///
    /// Bu uçta duruyor çünkü oyundan dönüldüğünde tazelenen uç bu:
    /// `home_screen` oyun sonrası `scoreWithLivesById` çağırıyor. Şeridin
    /// oynadıktan hemen sonra güncellenmesi buna bağlı.
    /// </summary>
    public bool PlayedToday { get; set; }

    /// <summary>Son yedi gün; ana ekrandaki seri şeridi için.</summary>
    public List<StreakDayResponse> StreakWeek { get; set; } = new();

    /// Premium üyenin bileti sınırsız (oyuna girerken bilet düşmez).
    public bool IsPremium { get; set; }
    public DateTime? PremiumUntil { get; set; }
}

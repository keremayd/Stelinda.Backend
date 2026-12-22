namespace Service.DataTransferObjects.Responses;

/// Yönetim panelinin sayıları ve listeleri. Gün İstanbul saatine göre
/// (IstanbulDay). Tanımlar panelin "Sayılar nasıl hesaplanıyor?" kutusunda ve
/// GetAdminDashboardQueryHandler'da. Listelerde kişi yalnız görünen adı ve
/// @kullanıcı adıyla (22 Ara 2026, kullanıcı isteği); e-posta ve kimlik yok.
public class AdminDashboardResponse
{
    public DateTime GeneratedAt { get; set; }
    /// İstanbul günü, "2026-12-21".
    public string Day { get; set; } = string.Empty;

    /// Son bir saatte iz bırakan kişi (oturum yenileme, günün ilk açılışı,
    /// kart cevabı). Yaklaşık.
    public int ActiveLastHour { get; set; }

    public AdminDashboardToday Today { get; set; } = new();
    public AdminDashboardRetention Retention { get; set; } = new();
    public AdminDashboardTotals Totals { get; set; } = new();

    /// Premium süresi bitmemiş kişiler (Premium sayısının listesi).
    public List<AdminDashboardPremiumUser> PremiumUsers { get; set; } = new();
    /// Bugün kart cevaplayanlar, kartı çok olandan aza (Oynanan kart
    /// sayısının kişilere dağılımı; en çok PlayersTodayLimit kişi).
    public List<AdminDashboardPlayer> PlayersToday { get; set; } = new();
    /// Bugün kart cevaplayan kişi sayısı (liste kısaltılmış olabilir).
    public int PlayersTodayCount { get; set; }
    public AdminDashboardLeaders Leaders { get; set; } = new();
}

public class AdminDashboardPerson
{
    /// Görünen ad; boşsa panel @kullanıcı adını gösterir.
    public string Name { get; set; } = string.Empty;
    public string Handle { get; set; } = string.Empty;
}

public class AdminDashboardPremiumUser : AdminDashboardPerson
{
    /// "trial" (App Store denemesi), "paid" (ücretli) ya da "other" (canlı
    /// App Store aboneliği yok, premium elle ya da başka yoldan verilmiş).
    public string Kind { get; set; } = string.Empty;
    public DateTime? Until { get; set; }
}

public class AdminDashboardPlayer : AdminDashboardPerson
{
    /// Bugün cevapladığı kelime (Oynanan kart ile aynı sayım).
    public int Cards { get; set; }
}

/// En çok kelime öğrenen 10 kişi ve içeriğin sonuna yaklaşanlar: yeni deste
/// çizdirmek için (22 Ara 2026, kullanıcı isteği).
public class AdminDashboardLeaders
{
    /// Patikadaki kart (bir üniteye bağlı karty satırı).
    public int TotalCards { get; set; }
    /// Kalan kart bu sayıya inince uyarı (bir desteden biraz fazla).
    public int WarnAt { get; set; }
    /// Kalan kartı WarnAt ya da daha az olan kişi (ilk 10'la sınırlı değil).
    public int NearEndCount { get; set; }
    public List<AdminDashboardLeader> Top { get; set; } = new();
}

public class AdminDashboardLeader : AdminDashboardPerson
{
    /// Öğrenilen kelime: en az bir kez doğru bilinen (profildeki sayımla aynı),
    /// yalnız patikadaki kartlardan.
    public int Learned { get; set; }
    public int Remaining { get; set; }
}

public class AdminDashboardToday
{
    public AdminDashboardDailyMetric Played { get; set; } = new();
    public AdminDashboardDailyMetric Opened { get; set; } = new();
    public AdminDashboardDailyMetric NewMembers { get; set; } = new();
    /// Bugün cevaplanan kişi × kelime çifti (yaklaşık; geçmiş günler yok).
    public int CardsPlayed { get; set; }
}

public class AdminDashboardDailyMetric
{
    public int Today { get; set; }
    /// Dün, şu anın 24 saat öncesine kadar.
    public int YesterdaySameTime { get; set; }
    public int YesterdayTotal { get; set; }
}

/// Ertesi gün dönüş: dün ilk kez açanlardan bugün de açanlar; önceki gün
/// aynı ölçü (önceki gün katılanlardan dün açanlar).
public class AdminDashboardRetention
{
    public int Cohort { get; set; }
    public int Returned { get; set; }
    public int PreviousCohort { get; set; }
    public int PreviousReturned { get; set; }
}

public class AdminDashboardTotals
{
    public int Members { get; set; }
    public int MembersToday { get; set; }
    /// Premium süresi bitmemiş kişi (user_premium; uygulamanın baktığı yer).
    public int Premium { get; set; }
    /// Canlı App Store aboneliklerinin denemede olanı ve ücretlisi.
    public int PremiumTrial { get; set; }
    public int PremiumPaid { get; set; }
    /// user_karty_learning satır sayısı ve bugün eklenenler.
    public int LearningRows { get; set; }
    public int LearningRowsToday { get; set; }
    /// Son 7 günde (bugün dahil) açan kişi ve ondan önceki 7 gün.
    public int Active7Days { get; set; }
    public int Active7DaysPrevious { get; set; }
}

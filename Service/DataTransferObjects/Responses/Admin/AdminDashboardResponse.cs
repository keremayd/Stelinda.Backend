namespace Service.DataTransferObjects.Responses;

/// Yönetim panelinin sayıları: yalnız toplamlar, kişi bilgisi yok. Gün
/// İstanbul saatine göre (IstanbulDay). Tanımlar panelin "Sayılar nasıl
/// hesaplanıyor?" kutusunda ve GetAdminDashboardQueryHandler'da.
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

namespace Service.DataTransferObjects.Responses;

/// PostHog'a `daily_totals` olayıyla giden sayılar; yalnız toplam, kişi yok.
public class DailySnapshotResponse
{
    /// İstanbul günü, "2026-12-16".
    public string Day { get; set; } = string.Empty;
    public int TotalMembers { get; set; }
    /// Uygulamayı ilk kez bugün açan hesaplar.
    public int NewMembersToday { get; set; }
    public int ActiveToday { get; set; }
    public int PlayedToday { get; set; }
    public int Active7Days { get; set; }
    /// Canlı App Store aboneliği (deneme dahil), iade edilmemiş ve bitmemiş.
    public int PremiumActive { get; set; }
    public int PremiumTrial { get; set; }
    public int PremiumPaid { get; set; }
    public int PremiumMonthly { get; set; }
    public int PremiumYearly { get; set; }
    /// Bugüne dek açılmış canlı abonelik (deneme dahil).
    public int SubscriptionsEver { get; set; }
    public bool Sent { get; set; }
}

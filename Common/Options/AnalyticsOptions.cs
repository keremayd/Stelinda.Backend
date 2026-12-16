namespace Common.Options;

/// <summary>
/// Sunucudan PostHog'a giden kullanım analizi (15 Ara 2026, kullanıcı
/// isteği: "toplam üye sayısını, abone sayısını görmek istiyorum").
///
/// Kimlik **gitmez**: olaylar tek bir sabit kimlikle (`stelinda-server`)
/// ve kişi profili açılmadan gönderilir; yalnız olay türü, plan, yöntem ve
/// sayılar. Yerelde kapalıdır (<see cref="Enabled"/> yalnız Cloud Run'da
/// açılır): yerel API aynı Neon veritabanını kullanıyor, denemeler panele
/// karışmasın.
/// </summary>
public class AnalyticsOptions
{
    public const string SectionName = "Analytics";

    /// <summary>Olay gönderilsin mi. Varsayılan kapalı.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// PostHog projesinin "write-only" anahtarı (Project token). Uygulamaya
    /// da gömülü; sır değil.
    /// </summary>
    public string PostHogProjectToken { get; set; } = string.Empty;

    /// <summary>PostHog AB sunucusu.</summary>
    public string PostHogHost { get; set; } = "https://eu.i.posthog.com";

    /// <summary>
    /// Günlük özet ucunun paylaşılan anahtarı (`X-Stelinda-Cron-Key`).
    /// Cloud Scheduler gönderir; Secret Manager'da `analytics-cron-key`.
    /// **Boşsa uç kapalıdır**, açık değil.
    /// </summary>
    public string CronKey { get; set; } = string.Empty;

    public bool CanSend =>
        Enabled &&
        !string.IsNullOrWhiteSpace(PostHogProjectToken) &&
        !string.IsNullOrWhiteSpace(PostHogHost);
}

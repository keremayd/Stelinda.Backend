namespace Common.Options;

/// <summary>
/// Yönetim panelinin (stelinda.com/admin, 21 Ara 2026) sayı ucu
/// `GET api/admin/dashboard`.
///
/// Kimlik JWT değil: uygulamada rol sistemi yok (giriş yapan herkes geçerdi).
/// Ucu yalnız sitenin Worker'ı çağırır, `X-Stelinda-Admin-Key` başlığıyla;
/// kullanıcıyı Worker Google ile doğrular, anahtar tarayıcıya hiç gitmez.
/// Secret Manager'da `admin-dashboard-key`, Worker'da `ADMIN_API_KEY`.
///
/// **Boşsa uç kapalıdır** (503), açık değil.
/// </summary>
public class AdminDashboardOptions
{
    public const string SectionName = "AdminDashboard";

    /// <summary>`X-Stelinda-Admin-Key` başlığında beklenen değer.</summary>
    public string Key { get; set; } = string.Empty;
}

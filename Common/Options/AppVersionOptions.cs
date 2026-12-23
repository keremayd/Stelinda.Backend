namespace Common.Options;

/// <summary>
/// Uygulamanın kabul edilen en düşük sürümü (23 Ara 2026, kullanıcı: "eski
/// sürümü kullanan kullanıcı kalmasın"). Apple'da zorunlu güncelleme yok;
/// uygulama açılışta ve öne gelişte `GET api/app/version`'a sorar, yüklü
/// sürüm bundan eskiyse "Yeni sürüm hazır" ekranını kapatılamaz biçimde
/// açar ve App Store'a götürür. Kontrol 1.2.0'dan itibaren var; daha eski
/// sürümler soru sormaz.
///
/// **Boşsa kimse engellenmez.** En düşük sürüm yalnız yeni sürüm App
/// Store'da yayına çıktıktan sonra yükseltilir (yoksa güncelleyemeyen
/// kullanıcı kilitli kalır). Yükseltmek: buradaki değeri değiştirip
/// yayımla; acil durumda `gcloud run services update stelinda-api
/// --update-env-vars AppVersion__IosMinimum=1.3.0` (sonraki yayın bu
/// dosyadaki değeri yazar, o yüzden buraya da işle).
/// </summary>
public class AppVersionOptions
{
    public const string SectionName = "AppVersion";

    /// <summary>iOS'ta kabul edilen en düşük sürüm, ör. "1.2.0". Boş: sınır yok.</summary>
    public string IosMinimum { get; set; } = string.Empty;

    /// <summary>Android için aynısı; uygulama Google Play'de yokken boş kalır.</summary>
    public string AndroidMinimum { get; set; } = string.Empty;
}

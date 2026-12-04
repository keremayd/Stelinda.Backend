using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Common.Enums;
using Common.Exceptions;
using Common.Extensions;

namespace Service.Helpers;

/// <summary>
/// Görünen ad (4 Ara 2026, kullanıcı kararı): ad ve soyad yerine tek alan,
/// ligde başkalarına yalnız bu görünür. Kullanıcı ister adını ister takma ad
/// yazar; soyad istenmez ve saklanmaz (veri en aza). Ad <c>firstname</c>
/// kolonunda durur, <c>lastname</c> eski kayıtlardan kalır ve hiçbir yerde
/// gösterilmez.
/// </summary>
public static class DisplayNameRules
{
    public const int MinLength = 2;
    public const int MaxLength = 20;

    // Harf (her alfabe), birleşik işaret, rakam, boşluk ve adlarda geçen
    // birkaç işaret. Emoji ve simge yok: yazı tipinde karşılığı yok, sıralama
    // satırında taşıyor.
    private static readonly Regex Allowed = new(@"^[\p{L}\p{M}\p{N} .'’\-_]+$");
    private static readonly Regex Disallowed = new(@"[^\p{L}\p{M}\p{N} .'’\-_]");
    private static readonly Regex HasLetterOrDigit = new(@"[\p{L}\p{N}]");
    private static readonly Regex Spaces = new(@"\s+");

    /// <summary>Boşlukları sadeleştirir: baştaki/sondaki atılır, aradakiler tek boşluk.</summary>
    public static string Clean(string? raw) =>
        Spaces.Replace((raw ?? string.Empty).Normalize(NormalizationForm.FormC), " ").Trim();

    /// <summary>Uzunluk, kullanıcının gördüğü karakter sayısı (uygulamadaki sayaçla aynı).</summary>
    public static int Length(string name) => new StringInfo(name).LengthInTextElements;

    /// <summary>Geçerliyse sadeleştirilmiş adı, değilse null döner.</summary>
    public static string? Normalize(string? raw)
    {
        var name = Clean(raw);
        var length = Length(name);
        if (length < MinLength || length > MaxLength) return null;
        if (!Allowed.IsMatch(name) || !HasLetterOrDigit.IsMatch(name)) return null;
        return name;
    }

    /// <summary>Geçersiz adda kayıt ve güncelleme uçlarının hatası (ad loglara yazılmaz).</summary>
    public static string Require(string? raw)
    {
        var name = Normalize(raw);
        if (name is not null) return name;

        var cleaned = Clean(raw);
        var reason = Length(cleaned) < MinLength ? "kısa"
            : Length(cleaned) > MaxLength ? "uzun"
            : "karakter";
        throw new StelindaException(
            ErrorCode.DisplayNameInvalid.CreateMessage(reason),
            ErrorCode.DisplayNameInvalid.GetDescription(reason),
            HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Google ve Apple'dan gelen addan görünen ad: yalnız ilk ad (soyad
    /// alınmaz). Uymayan karakterler atılır, uzunsa kısaltılır; hiçbiri
    /// olmazsa boş döner ve ligde varsayılan ad görünür, kullanıcı
    /// profilden yazar.
    /// </summary>
    public static string FromProvider(string? givenName, string? fullName)
    {
        var firstWordOfFull = Clean(fullName).Split(' ', 2)[0];
        foreach (var candidate in new[] { givenName, firstWordOfFull })
        {
            var stripped = Clean(Disallowed.Replace(Clean(candidate), string.Empty));
            var elements = new StringInfo(stripped);
            if (elements.LengthInTextElements > MaxLength)
                stripped = elements.SubstringByTextElements(0, MaxLength).Trim();
            var name = Normalize(stripped);
            if (name is not null) return name;
        }

        return string.Empty;
    }

    /// <summary>Hesap açılırken @kullanıcı adının kaynağı: görünen ad, yoksa e-postanın başı.</summary>
    public static string Slug(string displayName, string email) =>
        (displayName.Length > 0 ? displayName : email.Split('@')[0]).ToSluggedUsername();
}

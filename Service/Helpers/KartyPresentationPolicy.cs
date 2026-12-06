using Common.Enums;
using Postgres.Models;

namespace Service.Helpers;

/// <summary>
/// Bir kartın hangi modda sunulacağına karar veren **tek nokta**.
///
/// Kural buraya toplandı çünkü sunum kararı zamanla büyüyecek: bugün
/// "tanıştı mı", yarın "tekrar zamanı geldi mi" (Leitner kutusu), sonra
/// "hangi soru tipi". Bunlar handler'ın içine dağılırsa kural okunamaz hâle
/// gelir ve iki ayrı yerde farklı davranmaya başlar.
///
/// Karar **yalnızca** kullanıcının o kelimeyle geçmişine bakar; kartın
/// içeriğine ya da puan bandına değil. O yüzden kart seçiminden bağımsız
/// test edilebiliyor.
/// </summary>
public static class KartyPresentationPolicy
{
    /// <param name="learning">
    /// Kullanıcının bu kartla geçmişi. <c>null</c> ise kelimeyle hiç
    /// karşılaşmamış demektir.
    /// </param>
    /// <param name="hasAudio">Kartın sesi üretilmiş mi; yoksa dinleme sorulamaz.</param>
    /// <param name="reviewTurn">
    /// Yalnız tekrar oyununun (Günün tekrarı) tekrar kartında, kartın oyundaki
    /// sırası (0'dan). Verilirse soru tipi kutudan değil sıradan gelir
    /// (<see cref="ForReviewTurn"/>).
    /// </param>
    public static KartyCardMode Decide(
        UserKartyLearning? learning, bool hasAudio, int? reviewTurn = null)
    {
        // Satırın **varlığı** yetmez: satır bir zamanlar yalnız doğru cevapta
        // oluşturuluyordu, yani eski kayıtlarda tanışma anı hiç yaşanmamış
        // olabilir. Tanışmanın kendi damgası var.
        if (learning?.IntroducedDate is null) return KartyCardMode.Introduce;
        return reviewTurn is int turn
            ? ForReviewTurn(turn, hasAudio)
            : ForBox(learning.Box, hasAudio);
    }

    /// <summary>
    /// Günün tekrarında sırayla dönen soru tipleri: anlam, yazım, dinleme,
    /// artikel. Arka arkaya iki soru aynı tipte olmaz.
    /// </summary>
    private static readonly KartyCardMode[] ReviewRotation =
    {
        KartyCardMode.PickImage,
        KartyCardMode.ArrangeLetters,
        KartyCardMode.Listen,
        KartyCardMode.PickArticle,
    };

    /// <summary>
    /// Yalnız tekrar oyununun soru tipi (6 Ara 2026, kullanıcı: "sadece
    /// artikel sormamalı, karışık olmalı"). Kutuya göre sorulunca oyun hep
    /// artikel soruyordu: vadesi gelen kelimelerin çoğu dün öğrenilmiş,
    /// yani kutu 1'de. Artikel ayrıca kendi takvimiyle Artikel adımında
    /// soruluyor; bu oyundaki artikel cevabı o takvime yazılmıyor. Tip artık
    /// kartın oyundaki sırasından gelir, artikel dört sorudan biri. Deste
    /// oyunundaki tekrarlar kutuya göre kalır (tanışma ve ilk test zaten
    /// tipleri karıştırıyor).
    ///
    /// Sesi olmayan kartta dinleme yerine anlam sorulur: yazıma düşseydi
    /// sıradaki soruyla aynı tip olurdu.
    /// </summary>
    public static KartyCardMode ForReviewTurn(int turn, bool hasAudio)
    {
        var mode = ReviewRotation[((turn % ReviewRotation.Length) + ReviewRotation.Length)
                                  % ReviewRotation.Length];
        return mode == KartyCardMode.Listen && !hasAudio ? KartyCardMode.PickImage : mode;
    }

    /// <summary>
    /// Kelime pekiştikçe zorlaşan soru sırası: önce anlam, sonra artikel,
    /// sonra yazım, en son dinleme. Yeni öğrenen hiçbir zaman yanlış yazılmış
    /// bir kelime görmez.
    /// </summary>
    public static KartyCardMode ForBox(int box, bool hasAudio) => box switch
    {
        <= 0 => KartyCardMode.PickImage,
        1 => KartyCardMode.PickArticle,
        2 => KartyCardMode.ArrangeLetters,
        _ => hasAudio ? KartyCardMode.Listen : KartyCardMode.ArrangeLetters,
    };
}

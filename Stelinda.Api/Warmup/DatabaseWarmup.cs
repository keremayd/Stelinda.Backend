using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Postgres;
using Service.Helpers;

namespace Stelinda.Api.Warmup;

/// <summary>
/// Soğuk açılışta ilk isteğin beklediği veritabanı işlerini sunucu kalkarken
/// arkada yapar.
///
/// Cloud Run boşta kalan örneği kapatıyor, Neon 5 dakika boşta kalınca
/// uyuyor. Uygulama açılınca ilk veritabanı isteği (oturum yenileme) şunları
/// sırayla bekliyordu: Neon'un uyanması, ilk bağlantı, EF modelinin kurulması
/// ve ilk sorgunun derlenmesi; ardından gelen istekler de şema yardımcılarını
/// (ölçüm, 9 Ara 2026: canlıda ~3–3,5 sn). Isınma bunları .NET'in kalkışıyla
/// ve istemcinin 401 → yenileme turuyla aynı anda yapar.
///
/// İstekler ısınmayı beklemez: ısınma bitmeden gelen istek aynı işi kendisi
/// yapar (bağlantı havuzu ortak, şema yardımcıları kilitli ve süreç başına
/// bir kez). Isınma hatası uygulamayı durdurmaz, yalnız loga düşer.
///
/// Cloud Run işlemciyi yalnız istek sürerken verir. İstek almayan örnekte
/// (soğuk açılışta Cloud Run çoğu zaman iki örnek açıyor) ısınma aç kalır:
/// ilk bağlantı 20–55 sn sonra zaman aşımına düşer, EF sorgusu ancak örnek
/// kapanırken çalışır ve iptal edilirken EF loga
/// <c>fail: ...Database.Connection[20004]</c> yazar (14 Ara 2026, her
/// kapanışta). İlk bağlantı kurulamadıysa ya da sunucu kapanıyorsa ısınmanın
/// geri kalanı yapılmaz.
/// </summary>
public static class DatabaseWarmup
{
    private static Task<bool> _firstConnection = Task.FromResult(false);

    /// İlk bağlantı denemesi bitince tamamlanır: bağlantı kurulduysa true.
    internal static Task<bool> FirstConnection => _firstConnection;

    /// Neon'u uyandırır ve havuza ilk bağlantıyı açar. EF aynı bağlantı
    /// dizesiyle aynı havuzu kullanır. Program'ın başında, servisler
    /// kurulmadan çağrılır.
    public static void Start(string connectionString)
    {
        _firstConnection = Task.Run(async () =>
        {
            var watch = Stopwatch.StartNew();
            try
            {
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync();
                await using var command = new NpgsqlCommand("SELECT 1", connection);
                await command.ExecuteScalarAsync();
                Console.WriteLine($"[warmup] database connection ready in {watch.ElapsedMilliseconds} ms");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"[warmup] database connection failed after {watch.ElapsedMilliseconds} ms: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        });
    }
}

/// <summary>
/// EF modelini kurar, ilk sorguyu derletir ve açılış ekranının uçlarının
/// kullandığı şema yardımcılarını çalıştırır. Sunucunun dinlemeye başlamasını
/// beklemez.
/// </summary>
public sealed class DatabaseWarmupService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;

    public DatabaseWarmupService(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    // Task.Run: model kurulumu senkron iş; StartAsync içinde koşarsa sunucunun
    // açılmasını bekletirdi.
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.Run(() => WarmAsync(stoppingToken), stoppingToken);

    private async Task WarmAsync(CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<StelindaContext>();

            // Model kurulumu yalnız işlemci; bağlantı açılırken yapılır.
            _ = context.Model;
            var modelMs = watch.ElapsedMilliseconds;

            // Bağlantı kurulamadıysa (çoğunlukla istek almayan, işlemcisiz
            // örnek) devam etmek yalnız loga hata yazar; ilk istek işi kendisi
            // yapar.
            if (!await DatabaseWarmup.FirstConnection)
            {
                Console.WriteLine("[warmup] skipped: no database connection");
                return;
            }
            // Model kurulumu işlemcisiz örnekte dakikalar sürebilir; o arada
            // sunucu kapanmaya başladıysa sorgu iptal edilecek, hiç başlama.
            cancellationToken.ThrowIfCancellationRequested();

            // EF'in sorgu hattını derletir. Kişisel veri taşımayan tablo.
            await context.Karty
                .AsNoTracking()
                .Select(k => k.KartyId)
                .Take(1)
                .ToListAsync(cancellationToken);
            var queryMs = watch.ElapsedMilliseconds;

            // Açılışta istenen uçların (patika, puan ve bilet, lig, öğrenme
            // istatistikleri, görevler, günlük giriş) şema yardımcıları.
            await UserDailyActivitySchemaHelper.EnsureCreatedAsync(context, cancellationToken);
            await UserScoreSchemaHelper.EnsureCreatedAsync(context, cancellationToken);
            await UserLeagueProgressSchemaHelper.EnsureCreatedAsync(context, cancellationToken);
            await UserModerationSchemaHelper.EnsureCreatedAsync(context, cancellationToken);
            await KartyLearningSchemaHelper.EnsureCreatedAsync(context, cancellationToken);
            await UserKartyHistorySchemaHelper.EnsureCreatedAsync(context, cancellationToken);
            await UserQuestClaimSchemaHelper.EnsureCreatedAsync(context, cancellationToken);
            await UserAvatarSchemaHelper.EnsureCreatedAsync(context, cancellationToken);

            Console.WriteLine(
                $"[warmup] done in {watch.ElapsedMilliseconds} ms (model {modelMs} ms, first query at {queryMs} ms)");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"[warmup] failed after {watch.ElapsedMilliseconds} ms: {ex.GetType().Name}: {ex.Message}");
        }
    }
}

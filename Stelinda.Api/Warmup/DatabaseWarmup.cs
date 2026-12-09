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
/// </summary>
public static class DatabaseWarmup
{
    private static Task _firstConnection = Task.CompletedTask;

    /// İlk bağlantı hazır olunca biter (hata da olsa).
    internal static Task FirstConnection => _firstConnection;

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
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"[warmup] database connection failed after {watch.ElapsedMilliseconds} ms: {ex.GetType().Name}: {ex.Message}");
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

            await DatabaseWarmup.FirstConnection;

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

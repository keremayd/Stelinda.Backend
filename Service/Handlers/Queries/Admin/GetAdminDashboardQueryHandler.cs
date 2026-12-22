using MediatR;
using Microsoft.EntityFrameworkCore;
using Postgres;
using Postgres.Abstractions;
using Postgres.Models;
using Service.DataTransferObjects.Requests;
using Service.DataTransferObjects.Responses;
using Service.Handlers.Commands;
using Service.Helpers;

namespace Service.Handlers.Queries;

/// Yönetim panelinin sayıları (21 Ara 2026, kullanıcı isteği). Yeni kolon
/// yok, hepsi mevcut tablolardan (kullanıcı kararı). Gün İstanbul saatine göre.
/// 22 Ara 2026'dan beri üç liste de var (kullanıcı isteği): premium üyeler,
/// bugün kart oynayanlar ve en çok öğrenen 10 kişi. Kişiden yalnız görünen ad
/// ve @kullanıcı adı okunur; e-posta ve kimlik cevaba girmez.
///
/// Yaklaşık olanlar (panelde de yazıyor):
/// - **Oynanan kart:** cevap başına kayıt yok. Bugün son doğru/artikel/yanlış
///   tarihi bugün olan kişi × kelime çifti sayılır; aynı kelime gün içinde
///   birkaç kez sorulursa bir. Tarihler üzerine yazıldığı için dünkü yok.
/// - **Son 1 saat:** "son görülme" kolonu yok. Oturum yenileme (yenileme
///   süresi her yenilemede 60 güne uzar, oradan geri hesaplanır), günün ilk
///   açılışı ve kart cevapları birleştirilir.
/// - **Dün bu saatte oynayan:** oynama anı tutulmuyor; dün o saate kadar açıp
///   gün içinde oynayanlar.
public class GetAdminDashboardQueryHandler : IRequestHandler<GetAdminDashboardRequest, AdminDashboardResponse>
{
    /// Kalan kart bu sayıya inince panel uyarır (kullanıcı: "son karta 10
    /// kartı kalan"; bir deste 8 kart).
    public const int LeaderWarnAt = 10;
    public const int LeaderCount = 10;
    /// Bugün oynayanlar listesinin en çok uzunluğu (cevap 15 sn'de bir iner).
    public const int PlayersTodayLimit = 100;

    private readonly StelindaContext _context;

    public GetAdminDashboardQueryHandler(IStelindaGenericRepository<User> userRepository)
    {
        _context = userRepository.GetDbContext();
    }

    public async Task<AdminDashboardResponse> Handle(GetAdminDashboardRequest request, CancellationToken cancellationToken)
    {
        await UserDailyActivitySchemaHelper.EnsureCreatedAsync(_context, cancellationToken);
        await KartyLearningSchemaHelper.EnsureCreatedAsync(_context, cancellationToken);
        await UserKartyHistorySchemaHelper.EnsureCreatedAsync(_context, cancellationToken);
        await AppleSubscriptionSchemaHelper.EnsureCreatedAsync(_context, cancellationToken);

        var utcNow = DateTime.UtcNow;
        var today = IstanbulDay.DateOf(utcNow);
        var yesterday = today.AddDays(-1);
        var (todayStartUtc, _) = IstanbulDay.UtcRangeOf(utcNow);
        var sameTimeYesterday = utcNow.AddDays(-1);
        var hourAgo = utcNow.AddHours(-1);

        var activity = _context.UserDailyActivities.AsNoTracking();
        var learning = _context.UserKartyLearnings.AsNoTracking();
        var history = _context.UserKartyHistories.AsNoTracking();

        var response = new AdminDashboardResponse
        {
            GeneratedAt = utcNow,
            Day = today.ToString("yyyy-MM-dd"),
        };

        // Günün satırı, o gün açılınca ya da oynanınca yazılır (kullanıcı ve
        // gün başına tek satır). Seri koruması kaçırılan günlerin satırını
        // sonradan açar: dünün sayımında bugün açılmış satırlar sayılmaz.
        var openedYesterday = activity.Where(a => a.ActivityDate == yesterday && a.CreatedAt < todayStartUtc);
        response.Today.Opened = new AdminDashboardDailyMetric
        {
            Today = await activity.CountAsync(a => a.ActivityDate == today, cancellationToken),
            YesterdaySameTime = await openedYesterday.CountAsync(a => a.CreatedAt <= sameTimeYesterday, cancellationToken),
            YesterdayTotal = await openedYesterday.CountAsync(cancellationToken),
        };
        response.Today.Played = new AdminDashboardDailyMetric
        {
            Today = await activity.CountAsync(a => a.ActivityDate == today && a.Played, cancellationToken),
            YesterdaySameTime = await openedYesterday.CountAsync(a => a.Played && a.CreatedAt <= sameTimeYesterday, cancellationToken),
            YesterdayTotal = await openedYesterday.CountAsync(a => a.Played, cancellationToken),
        };

        // Yeni üye: o günden önce hiç satırı olmayan (ilk açılışı o gün).
        var firstToday = activity.Where(a => a.ActivityDate == today &&
            !activity.Any(b => b.UserId == a.UserId && b.ActivityDate < today));
        var firstYesterday = openedYesterday.Where(a =>
            !activity.Any(b => b.UserId == a.UserId && b.ActivityDate < yesterday));
        var dayBefore = yesterday.AddDays(-1);
        var firstDayBefore = activity.Where(a => a.ActivityDate == dayBefore &&
            !activity.Any(b => b.UserId == a.UserId && b.ActivityDate < dayBefore));
        response.Today.NewMembers = new AdminDashboardDailyMetric
        {
            Today = await firstToday.CountAsync(cancellationToken),
            YesterdaySameTime = await firstYesterday.CountAsync(a => a.CreatedAt <= sameTimeYesterday, cancellationToken),
            YesterdayTotal = await firstYesterday.CountAsync(cancellationToken),
        };

        // Ertesi gün dönüş: dün katılanlardan bugün, önceki gün katılanlardan
        // dün açanlar (koruma satırı açılış sayılmaz).
        response.Retention = new AdminDashboardRetention
        {
            Cohort = response.Today.NewMembers.YesterdayTotal,
            Returned = await firstYesterday.CountAsync(a =>
                activity.Any(b => b.UserId == a.UserId && b.ActivityDate == today && !b.Frozen), cancellationToken),
            PreviousCohort = await firstDayBefore.CountAsync(cancellationToken),
            PreviousReturned = await firstDayBefore.CountAsync(a =>
                activity.Any(b => b.UserId == a.UserId && b.ActivityDate == yesterday && b.CreatedAt < todayStartUtc),
                cancellationToken),
        };

        var playedPairs = learning
            .Where(l => l.LastCorrectDate >= todayStartUtc ||
                        (l.LastArticleAnsweredDate != null && l.LastArticleAnsweredDate >= todayStartUtc))
            .Select(l => new { l.UserId, l.KartyId })
            .Union(history
                .Where(h => h.LastWrongDate >= todayStartUtc)
                .Select(h => new { h.UserId, h.KartyId }));
        response.Today.CardsPlayed = await playedPairs.CountAsync(cancellationToken);

        // Oynanan kartın kişilere dağılımı: aynı çiftler, kişiye göre.
        var players = await playedPairs
            .GroupBy(p => p.UserId)
            .Select(g => new { UserId = g.Key, Cards = g.Count() })
            .ToListAsync(cancellationToken);
        response.PlayersTodayCount = players.Count;
        var topPlayers = players
            .OrderByDescending(p => p.Cards)
            .ThenBy(p => p.UserId, StringComparer.Ordinal)
            .Take(PlayersTodayLimit)
            .ToList();

        // Yenileme süresi her yenilemede şimdi + 60 gün yazılır; son bir saatte
        // yenilenenin süresi 60 gün eksi bir saatten ileride.
        var refreshedSince = utcNow.AddDays(CreateTokenCommandHandler.RefreshTokenLifetimeDays).AddHours(-1);
        response.ActiveLastHour = await _context.Users.AsNoTracking()
            .Where(u => u.RefreshTokenExpiryTime > refreshedSince)
            .Select(u => u.Id)
            .Union(activity.Where(a => a.CreatedAt >= hourAgo && !a.Frozen).Select(a => a.UserId))
            .Union(learning
                .Where(l => l.LastCorrectDate >= hourAgo ||
                            (l.LastArticleAnsweredDate != null && l.LastArticleAnsweredDate >= hourAgo))
                .Select(l => l.UserId))
            .Union(history.Where(h => h.LastWrongDate >= hourAgo).Select(h => h.UserId))
            .CountAsync(cancellationToken);

        var weekStart = today.AddDays(-6);
        var previousWeekStart = today.AddDays(-13);
        var learningRowsToday = await learning.CountAsync(l => l.FirstLearnedDate >= todayStartUtc, cancellationToken);
        response.Totals = new AdminDashboardTotals
        {
            Members = await _context.Users.CountAsync(cancellationToken),
            MembersToday = response.Today.NewMembers.Today,
            Premium = await _context.UserPremiums.AsNoTracking()
                .CountAsync(p => p.PremiumUntil != null && p.PremiumUntil > utcNow, cancellationToken),
            LearningRows = await learning.CountAsync(cancellationToken),
            LearningRowsToday = learningRowsToday,
            Active7Days = await activity
                .Where(a => a.ActivityDate >= weekStart && !a.Frozen)
                .Select(a => a.UserId).Distinct().CountAsync(cancellationToken),
            Active7DaysPrevious = await activity
                .Where(a => a.ActivityDate >= previousWeekStart && a.ActivityDate < weekStart && !a.Frozen)
                .Select(a => a.UserId).Distinct().CountAsync(cancellationToken),
        };

        // Deneme ve ücretli ayrımı canlı App Store aboneliklerinden (günlük
        // özetle aynı kural, ApplePremium.WasTrial).
        var active = await _context.AppleSubscriptions.AsNoTracking()
            .Where(s => s.Environment == ApplePremium.ProductionEnvironment &&
                        s.RevokedAt == null && s.ExpiresAt > utcNow)
            .Select(s => new { s.UserId, s.InTrial, s.ExpiresAt, s.UpdatedAt })
            .ToListAsync(cancellationToken);
        response.Totals.PremiumTrial = active.Count(s => ApplePremium.WasTrial(s.InTrial, s.ExpiresAt, s.UpdatedAt));
        response.Totals.PremiumPaid = active.Count - response.Totals.PremiumTrial;

        // Premium sayısının listesi: aynı kural (premium süresi bitmemiş);
        // türü kişinin en geç biten canlı App Store aboneliğinden.
        var premiumRows = await _context.UserPremiums.AsNoTracking()
            .Where(p => p.PremiumUntil != null && p.PremiumUntil > utcNow)
            .Select(p => new { p.UserId, p.PremiumUntil })
            .ToListAsync(cancellationToken);
        var appleKind = active
            .GroupBy(s => s.UserId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(s => s.ExpiresAt).First() is var s &&
                     ApplePremium.WasTrial(s.InTrial, s.ExpiresAt, s.UpdatedAt) ? "trial" : "paid");

        // En çok öğrenen 10 kişi: patikadaki kartlardan en az bir kez doğru
        // bilinenler (profildeki "öğrendiği kelime" sayımı). Kalan kart azaldıkça
        // yeni deste gerekir; uyarı için WarnAt'a inenler ayrıca sayılır.
        var pathCards = _context.Karty.AsNoTracking().Where(k => k.UnitId != null);
        var totalCards = await pathCards.CountAsync(cancellationToken);
        var learnedPerUser = learning
            .Where(l => l.CorrectCount > 0 && pathCards.Any(k => k.KartyId == l.KartyId))
            .GroupBy(l => l.UserId)
            .Select(g => new { UserId = g.Key, Learned = g.Count() });
        var leaders = await learnedPerUser
            .OrderByDescending(x => x.Learned)
            .ThenBy(x => x.UserId)
            .Take(LeaderCount)
            .ToListAsync(cancellationToken);
        var nearEndFrom = totalCards - LeaderWarnAt;
        var nearEndCount = totalCards == 0
            ? 0
            : await learnedPerUser.CountAsync(x => x.Learned >= nearEndFrom, cancellationToken);

        // Adlar tek sorguda: yalnız görünen ad ve @kullanıcı adı.
        var ids = premiumRows.Select(p => p.UserId)
            .Concat(topPlayers.Select(p => p.UserId))
            .Concat(leaders.Select(l => l.UserId))
            .Distinct()
            .ToList();
        Dictionary<string, (string Name, string Handle)> people = ids.Count == 0
            ? new()
            : (await _context.Users.AsNoTracking()
                .Where(u => ids.Contains(u.Id))
                .Select(u => new { u.Id, u.FirstName, u.UserNickname })
                .ToListAsync(cancellationToken))
            .ToDictionary(u => u.Id, u => ((u.FirstName ?? string.Empty).Trim(), u.UserNickname ?? string.Empty));
        T Person<T>(string userId, T person) where T : AdminDashboardPerson
        {
            if (people.TryGetValue(userId, out var p))
            {
                person.Name = p.Name;
                person.Handle = p.Handle;
            }
            return person;
        }

        response.PremiumUsers = premiumRows
            .Select(p => Person(p.UserId, new AdminDashboardPremiumUser
            {
                Kind = appleKind.GetValueOrDefault(p.UserId, "other"),
                Until = p.PremiumUntil,
            }))
            .OrderBy(p => p.Kind switch { "paid" => 0, "trial" => 1, _ => 2 })
            .ThenBy(p => p.Until)
            .ToList();
        response.PlayersToday = topPlayers
            .Select(p => Person(p.UserId, new AdminDashboardPlayer { Cards = p.Cards }))
            .ToList();
        response.Leaders = new AdminDashboardLeaders
        {
            TotalCards = totalCards,
            WarnAt = LeaderWarnAt,
            NearEndCount = nearEndCount,
            Top = leaders
                .Select(l => Person(l.UserId, new AdminDashboardLeader
                {
                    Learned = l.Learned,
                    Remaining = Math.Max(0, totalCards - l.Learned),
                }))
                .ToList(),
        };

        return response;
    }
}

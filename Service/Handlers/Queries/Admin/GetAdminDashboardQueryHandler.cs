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
/// yok, hepsi mevcut tablolardan (kullanıcı kararı); kişi bilgisi okunmaz,
/// yalnız sayılır. Gün İstanbul saatine göre.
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

        response.Today.CardsPlayed = await learning
            .Where(l => l.LastCorrectDate >= todayStartUtc ||
                        (l.LastArticleAnsweredDate != null && l.LastArticleAnsweredDate >= todayStartUtc))
            .Select(l => new { l.UserId, l.KartyId })
            .Union(history
                .Where(h => h.LastWrongDate >= todayStartUtc)
                .Select(h => new { h.UserId, h.KartyId }))
            .CountAsync(cancellationToken);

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
            .Select(s => new { s.InTrial, s.ExpiresAt, s.UpdatedAt })
            .ToListAsync(cancellationToken);
        response.Totals.PremiumTrial = active.Count(s => ApplePremium.WasTrial(s.InTrial, s.ExpiresAt, s.UpdatedAt));
        response.Totals.PremiumPaid = active.Count - response.Totals.PremiumTrial;

        return response;
    }
}

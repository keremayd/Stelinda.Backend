using MediatR;
using Microsoft.EntityFrameworkCore;
using Postgres;
using Postgres.Abstractions;
using Postgres.Models;
using Service.DataTransferObjects.Requests;
using Service.DataTransferObjects.Responses;
using Service.Helpers;

namespace Service.Handlers.Commands;

/// Toplam üye, bugün açan/oynayan, son 7 gün ve canlı abonelik sayıları
/// (deneme ve ücretli ayrı). Yalnız sayılar okunur ve gönderilir; kişi
/// bilgisi okunmaz. Günde bir kez çalıştığı için Neon'u da günde bir kez
/// uyandırır (sağlık ucu veritabanına dokunmaz, bu ayrı).
public class SendDailySnapshotCommandHandler : IRequestHandler<SendDailySnapshotRequest, DailySnapshotResponse>
{
    private readonly StelindaContext _context;
    private readonly ServerAnalytics _analytics;

    public SendDailySnapshotCommandHandler(IStelindaGenericRepository<User> userRepository, ServerAnalytics analytics)
    {
        _context = userRepository.GetDbContext();
        _analytics = analytics;
    }

    public async Task<DailySnapshotResponse> Handle(SendDailySnapshotRequest request, CancellationToken cancellationToken)
    {
        await UserDailyActivitySchemaHelper.EnsureCreatedAsync(_context, cancellationToken);
        await AppleSubscriptionSchemaHelper.EnsureCreatedAsync(_context, cancellationToken);

        var utcNow = DateTime.UtcNow;
        var today = IstanbulDay.DateOf(utcNow);
        var weekStart = today.AddDays(-6);
        var activity = _context.UserDailyActivities.AsNoTracking();

        var response = new DailySnapshotResponse
        {
            Day = today.ToString("yyyy-MM-dd"),
            TotalMembers = await _context.Users.CountAsync(cancellationToken),
            ActiveToday = await activity.Where(a => a.ActivityDate == today)
                .Select(a => a.UserId).Distinct().CountAsync(cancellationToken),
            PlayedToday = await activity.Where(a => a.ActivityDate == today && a.Played)
                .Select(a => a.UserId).Distinct().CountAsync(cancellationToken),
            Active7Days = await activity.Where(a => a.ActivityDate >= weekStart)
                .Select(a => a.UserId).Distinct().CountAsync(cancellationToken),
            NewMembersToday = await activity.GroupBy(a => a.UserId)
                .Where(g => g.Min(a => a.ActivityDate) == today).CountAsync(cancellationToken),
        };

        var production = _context.AppleSubscriptions.AsNoTracking()
            .Where(s => s.Environment == ApplePremium.ProductionEnvironment);
        response.SubscriptionsEver = await production.CountAsync(cancellationToken);
        var active = await production
            .Where(s => s.RevokedAt == null && s.ExpiresAt > utcNow)
            .Select(s => new { s.ProductId, s.InTrial, s.ExpiresAt, s.UpdatedAt })
            .ToListAsync(cancellationToken);
        response.PremiumActive = active.Count;
        response.PremiumTrial = active.Count(s => ApplePremium.WasTrial(s.InTrial, s.ExpiresAt, s.UpdatedAt));
        response.PremiumPaid = response.PremiumActive - response.PremiumTrial;
        response.PremiumMonthly = active.Count(s => ApplePremium.PlanOf(s.ProductId) == "monthly");
        response.PremiumYearly = active.Count(s => ApplePremium.PlanOf(s.ProductId) == "yearly");

        await _analytics.CaptureAsync("daily_totals", new Dictionary<string, object?>
        {
            ["day"] = response.Day,
            ["total_members"] = response.TotalMembers,
            ["new_members_today"] = response.NewMembersToday,
            ["active_today"] = response.ActiveToday,
            ["played_today"] = response.PlayedToday,
            ["active_7d"] = response.Active7Days,
            ["premium_active"] = response.PremiumActive,
            ["premium_trial"] = response.PremiumTrial,
            ["premium_paid"] = response.PremiumPaid,
            ["premium_monthly"] = response.PremiumMonthly,
            ["premium_yearly"] = response.PremiumYearly,
            ["subscriptions_ever"] = response.SubscriptionsEver,
        }, cancellationToken);
        response.Sent = _analytics.Enabled;
        return response;
    }
}

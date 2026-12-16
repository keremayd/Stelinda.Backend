using Common.Options;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Postgres;
using Postgres.Abstractions;
using Postgres.Models;
using Service.DataTransferObjects.Requests;
using Service.DataTransferObjects.Responses;
using Service.Helpers;

namespace Service.Handlers.Commands;

/// App Store Server Notifications V2: yenileme, iptal, iade, bitiş. Her
/// bildirimdeki imzalı işlem premium süresini yeniden yazar
/// (ApplePremium.ApplyAsync). Ödemesi başarısız olup ek süreye (grace period)
/// giren abonelikte premium ek sürenin sonuna kadar sürer.
///
/// Kullanım analizi: kayıttaki farktan çıkan olaylara (ApplePremium) ek
/// olarak yalnız bildirimin söylediği durumlar da PostHog'a gider: deneme ya
/// da abonelik iptali (otomatik yenileme kapandı), bitiş, ödeme alınamaması.
public class HandleAppleNotificationCommandHandler : IRequestHandler<AppleNotificationRequest, AppleNotificationResponse>
{
    private readonly StelindaContext _context;
    private readonly AppleOptions _apple;
    private readonly ILogger<HandleAppleNotificationCommandHandler> _logger;
    private readonly ServerAnalytics _analytics;

    public HandleAppleNotificationCommandHandler(
        IStelindaGenericRepository<User> userRepository,
        IOptions<AppleOptions> apple,
        ILogger<HandleAppleNotificationCommandHandler> logger,
        ServerAnalytics analytics)
    {
        _context = userRepository.GetDbContext();
        _apple = apple.Value;
        _logger = logger;
        _analytics = analytics;
    }

    public async Task<AppleNotificationResponse> Handle(AppleNotificationRequest request, CancellationToken cancellationToken)
    {
        var payload = AppleSignedData.Verify(request.SignedPayload);
        if (payload == null) return new AppleNotificationResponse { Valid = false };

        var type = payload.Value.GetString("notificationType");
        if (!payload.Value.TryGetProperty("data", out var data))
        {
            _logger.LogInformation("Apple bildirimi (veri yok): {Type}", type);
            return new AppleNotificationResponse { Valid = true };
        }

        var transaction = AppleSignedData.Verify(data.GetString("signedTransactionInfo"));
        if (transaction == null)
        {
            _logger.LogInformation("Apple bildirimi (işlem yok): {Type}", type);
            return new AppleNotificationResponse { Valid = true };
        }

        var utcNow = DateTime.UtcNow;
        var (outcome, userId, premiumUntil, events) = await ApplePremium.ApplyAsync(
            _context, transaction.Value, _apple.ClientId, null, utcNow, cancellationToken);

        // Ödeme alınamadı ama Apple ek süre tanıdı: premium o süre boyunca sürer.
        var renewal = AppleSignedData.Verify(data.GetString("signedRenewalInfo"));
        var graceUntil = renewal?.GetDate("gracePeriodExpiresDate");
        if (outcome == ApplePremium.Outcome.Applied && userId != null &&
            graceUntil.HasValue && graceUntil > (premiumUntil ?? utcNow) &&
            transaction.Value.GetDate("revocationDate") == null)
        {
            var premium = _context.UserPremiums.First(p => p.UserId == userId);
            premium.PremiumUntil = graceUntil;
            premium.UpdatedAt = utcNow;
            await _context.SaveChangesAsync(cancellationToken);
        }

        var subtype = payload.Value.GetString("subtype");
        if (outcome == ApplePremium.Outcome.Applied &&
            transaction.Value.GetString("environment") == ApplePremium.ProductionEnvironment)
        {
            var notified = NotificationEvent(type, subtype, transaction.Value);
            await _analytics.CaptureAsync(notified == null ? events : events.Append(notified), cancellationToken);
        }

        _logger.LogInformation("Apple bildirimi {Type}/{Subtype}: {Outcome}",
            type, subtype, outcome);
        return new AppleNotificationResponse { Valid = true, Applied = outcome == ApplePremium.Outcome.Applied };
    }

    /// Kayıtta iz bırakmayan durumlar: yalnız bildirim söyler.
    private static AnalyticsEvent? NotificationEvent(string? type, string? subtype, System.Text.Json.JsonElement transaction)
    {
        var properties = new Dictionary<string, object?>
        {
            ["plan"] = ApplePremium.PlanOf(transaction.GetString("productId") ?? string.Empty),
            ["trial"] = ApplePremium.IsTrial(transaction),
        };
        switch (type)
        {
            case "DID_CHANGE_RENEWAL_STATUS" when subtype == "AUTO_RENEW_DISABLED":
                return new AnalyticsEvent("subscription_cancelled", properties);
            case "DID_CHANGE_RENEWAL_STATUS" when subtype == "AUTO_RENEW_ENABLED":
                return new AnalyticsEvent("subscription_resumed", properties);
            case "EXPIRED":
                properties["reason"] = subtype;
                return new AnalyticsEvent("subscription_expired", properties);
            case "DID_FAIL_TO_RENEW":
                properties["grace_period"] = subtype == "GRACE_PERIOD";
                return new AnalyticsEvent("subscription_billing_failed", properties);
            default:
                return null;
        }
    }
}

using Microsoft.EntityFrameworkCore;
using Postgres;
using Postgres.Models;
using System.Text.Json;

namespace Service.Helpers;

/// Doğrulanmış bir App Store işlemini premium süresine çevirir. Satın alma
/// (uygulamadan) ve App Store sunucu bildirimi (yenileme, iade, bitiş) aynı
/// kuralı kullanır: iptal edilmiş işlem premium'u hemen bitirir, değilse
/// premium işlemin bitişine kadar sürer.
///
/// Kullanım analizi için kaydın nasıl değiştiğine göre olay da üretir
/// (yalnız canlı ortam): yeni abonelik, yenileme, denemeden ücretliye geçiş,
/// yeniden abone olma, iade, plan değişikliği. Olaylar kayıttaki farktan
/// çıkar, kaynaktan değil: aynı işlem hem bildirimle hem uygulamadan gelse
/// de bir kez sayılır.
public static class ApplePremium
{
    public const string ProductPrefix = "com.stelinda.app.premium.";
    public const string ProductionEnvironment = "Production";

    public enum Outcome { Applied, WrongBundle, WrongProduct, UnknownSubscription }

    /// Apple `offerType` 1 = tanıtım teklifi; bizde tek tanıtım teklifi
    /// 1 haftalık ücretsiz deneme.
    public static bool IsTrial(JsonElement transaction)
    {
        if (!transaction.TryGetProperty("offerType", out var offerType) ||
            offerType.ValueKind != JsonValueKind.Number || offerType.GetInt32() != 1)
        {
            return false;
        }
        var discount = transaction.GetString("offerDiscountType");
        return discount == null || discount == "FREE_TRIAL";
    }

    /// "com.stelinda.app.premium.monthly" → "monthly".
    public static string PlanOf(string productId) =>
        productId.StartsWith(ProductPrefix, StringComparison.Ordinal)
            ? productId[ProductPrefix.Length..]
            : productId;

    /// [userId] null ise kullanıcı aboneliğin kaydından bulunur (bildirim).
    public static async Task<(Outcome Outcome, string? UserId, DateTime? PremiumUntil, IReadOnlyList<AnalyticsEvent> Events)> ApplyAsync(
        StelindaContext context,
        JsonElement transaction,
        string bundleId,
        string? userId,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var none = Array.Empty<AnalyticsEvent>();
        if (transaction.GetString("bundleId") != bundleId) return (Outcome.WrongBundle, null, null, none);

        var productId = transaction.GetString("productId") ?? string.Empty;
        var originalId = transaction.GetString("originalTransactionId");
        if (!productId.StartsWith(ProductPrefix, StringComparison.Ordinal) || string.IsNullOrEmpty(originalId))
        {
            return (Outcome.WrongProduct, null, null, none);
        }

        await AppleSubscriptionSchemaHelper.EnsureCreatedAsync(context, cancellationToken);

        var subscription = await context.AppleSubscriptions
            .FirstOrDefaultAsync(s => s.OriginalTransactionId == originalId, cancellationToken);
        var isNew = subscription == null;
        if (subscription == null)
        {
            if (userId == null) return (Outcome.UnknownSubscription, null, null, none);
            subscription = new AppleSubscription { OriginalTransactionId = originalId };
            context.AppleSubscriptions.Add(subscription);
        }
        var previous = isNew
            ? null
            : new SubscriptionState(subscription.ProductId, subscription.ExpiresAt, subscription.RevokedAt,
                WasTrial(subscription.InTrial, subscription.ExpiresAt, subscription.UpdatedAt));

        // Aynı Apple aboneliği başka bir hesapla geri yüklenirse premium o hesaba
        // geçer: abonelik aynı anda tek hesapta.
        var previousUser = subscription.UserId;
        if (userId != null) subscription.UserId = userId;
        var owner = subscription.UserId;

        var expires = transaction.GetDate("expiresDate");
        var revoked = transaction.GetDate("revocationDate");
        var trial = IsTrial(transaction);
        subscription.ProductId = productId;
        subscription.Environment = transaction.GetString("environment") ?? string.Empty;
        subscription.ExpiresAt = expires;
        subscription.RevokedAt = revoked;
        subscription.InTrial = trial;
        subscription.UpdatedAt = utcNow;

        var premiumUntil = revoked.HasValue ? utcNow : expires ?? utcNow;
        await SetPremiumUntilAsync(context, owner, premiumUntil, utcNow, cancellationToken);
        if (!string.IsNullOrEmpty(previousUser) && previousUser != owner)
        {
            await SetPremiumUntilAsync(context, previousUser, utcNow, utcNow, cancellationToken);
        }

        await context.SaveChangesAsync(cancellationToken);

        var events = subscription.Environment == ProductionEnvironment
            ? ChangesOf(previous, productId, expires, revoked, trial, utcNow)
            : none;
        return (Outcome.Applied, owner, premiumUntil, events);
    }

    /// Kaydın değişiklikten önceki hâli (olay üretmek için).
    public sealed record SubscriptionState(string ProductId, DateTime? ExpiresAt, DateTime? RevokedAt, bool InTrial);

    /// Deneme bilgisi 16 Ara 2026'dan önceki kayıtlarda yok: dönemi bir
    /// haftadan kısaysa denemedir (ücretli en kısa dönem bir ay).
    public static bool WasTrial(bool? inTrial, DateTime? expiresAt, DateTime updatedAt) =>
        inTrial ?? (expiresAt.HasValue && expiresAt.Value - updatedAt < TimeSpan.FromDays(8));

    /// Kaydın önceki ve yeni hâlinden olaylar. Önceki kayıt yoksa abonelik
    /// yeni başlamıştır.
    public static IReadOnlyList<AnalyticsEvent> ChangesOf(
        SubscriptionState? previous, string productId, DateTime? expires, DateTime? revoked, bool trial, DateTime utcNow)
    {
        var plan = PlanOf(productId);
        var events = new List<AnalyticsEvent>();
        if (previous == null)
        {
            events.Add(new AnalyticsEvent("subscription_started",
                new Dictionary<string, object?> { ["plan"] = plan, ["trial"] = trial }));
            return events;
        }

        if (previous.RevokedAt == null && revoked != null)
        {
            events.Add(new AnalyticsEvent("subscription_refunded",
                new Dictionary<string, object?> { ["plan"] = plan, ["trial"] = previous.InTrial }));
            return events;
        }

        if (previous.ProductId != productId && !string.IsNullOrEmpty(previous.ProductId))
        {
            events.Add(new AnalyticsEvent("subscription_plan_changed",
                new Dictionary<string, object?> { ["from"] = PlanOf(previous.ProductId), ["to"] = plan }));
        }

        // Bitiş ileri gittiyse yeni bir dönem başladı. Bir dakikalık pay:
        // aynı işlem ikinci kez gelince olay üretmesin.
        if (expires.HasValue && revoked == null &&
            (previous.ExpiresAt == null || expires.Value > previous.ExpiresAt.Value.AddMinutes(1)))
        {
            var wasExpired = previous.ExpiresAt.HasValue && previous.ExpiresAt.Value < utcNow.AddMinutes(-5);
            var name = wasExpired
                ? "subscription_restarted"
                : previous.InTrial && !trial
                    ? "trial_converted"
                    : trial
                        ? null
                        : "subscription_renewed";
            if (name != null)
            {
                events.Add(new AnalyticsEvent(name,
                    new Dictionary<string, object?> { ["plan"] = plan, ["trial"] = trial }));
            }
        }
        return events;
    }

    private static async Task SetPremiumUntilAsync(
        StelindaContext context, string userId, DateTime until, DateTime utcNow, CancellationToken cancellationToken)
    {
        var premium = await context.UserPremiums.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);
        if (premium == null)
        {
            premium = new UserPremium { UserId = userId };
            context.UserPremiums.Add(premium);
        }
        premium.PremiumUntil = DateTime.SpecifyKind(until, DateTimeKind.Utc);
        premium.UpdatedAt = utcNow;
    }
}

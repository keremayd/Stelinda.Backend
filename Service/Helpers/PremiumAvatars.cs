using Microsoft.EntityFrameworkCore;
using Postgres;

namespace Service.Helpers;

/// <summary>
/// Premium avatarı geçerli olan kullanıcılar: premium avatar seçmiş ve
/// premiumu sürüyor. Premium bitmişse sözlükte yoktur, profil resmi
/// <c>profilephoto</c>'dan gelir (<see cref="AvatarCatalog.KeyFor(string?, string?, string)"/>).
/// </summary>
public static class PremiumAvatars
{
    public static async Task<Dictionary<string, string>> ActiveAsync(
        StelindaContext context,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0) return new Dictionary<string, string>();
        await UserAvatarSchemaHelper.EnsureCreatedAsync(context, cancellationToken);

        var utcNow = DateTime.UtcNow;
        var ids = userIds.Distinct().ToList();
        var rows = await (
                from avatar in context.UserAvatars.AsNoTracking()
                join premium in context.UserPremiums.AsNoTracking()
                    on avatar.UserId equals premium.UserId
                where ids.Contains(avatar.UserId)
                      && premium.PremiumUntil != null
                      && premium.PremiumUntil > utcNow
                select new { avatar.UserId, avatar.PremiumAvatar })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.UserId, r => r.PremiumAvatar);
    }

    public static async Task<string?> ActiveAsync(
        StelindaContext context, string userId, CancellationToken cancellationToken)
    {
        var map = await ActiveAsync(context, new[] { userId }, cancellationToken);
        return map.GetValueOrDefault(userId);
    }

    /// <summary>Premium avatar seçimini kaldırır (ücretsiz avatar ya da fotoğraf seçildi).</summary>
    public static async Task ClearAsync(
        StelindaContext context, string userId, CancellationToken cancellationToken)
    {
        await UserAvatarSchemaHelper.EnsureCreatedAsync(context, cancellationToken);
        await context.UserAvatars
            .Where(a => a.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
    }
}

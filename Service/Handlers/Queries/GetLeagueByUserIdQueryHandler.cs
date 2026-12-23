using AwsService.Abstractions;
using Common.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Postgres;
using Postgres.Abstractions;
using Postgres.Models;
using Service.DataTransferObjects.Requests;
using Service.DataTransferObjects.Responses;
using Service.Helpers;

namespace Service.Handlers.Queries;

public class GetLeagueByUserIdQueryHandler : IRequestHandler<GetLeagueByUserIdRequest, LeagueProgressResponse>
{
    private readonly StelindaContext _context;
    private readonly IAwsService _awsService;

    public GetLeagueByUserIdQueryHandler(
        IStelindaGenericRepository<User> userRepository,
        IAwsService awsService)
    {
        _context = userRepository.GetDbContext();
        _awsService = awsService;
    }

    /// <summary>
    /// Fotoğraf ya da seçilen avatar; ikisi de yoksa kullanıcının varsayılan
    /// avatarı (22 Ara 2026; önceden adres boş, satırda baş harfler vardı).
    /// </summary>
    private string _buildPhotoUrl(
        string? profilePhotoKey, IReadOnlyDictionary<string, string> premiumAvatars, string userId)
    {
        return _awsService.GeneratePreSignedUrl(
            AvatarCatalog.KeyFor(profilePhotoKey, premiumAvatars.GetValueOrDefault(userId), userId),
            BucketType.ProfilePhotos);
    }

    public async Task<LeagueProgressResponse> Handle(GetLeagueByUserIdRequest request, CancellationToken cancellationToken)
    {
        await UserLeagueProgressSchemaHelper.EnsureCreatedAsync(_context, cancellationToken);
        await UserDailyActivitySchemaHelper.EnsureCreatedAsync(_context, cancellationToken);

        var utcNow = DateTime.UtcNow;
        var seasonKey = LeagueRules.GetCurrentSeasonKey(utcNow);

        var progress = await LeagueProgressSeeder.GetOrCreateAsync(
            _context,
            request.UserId,
            seasonKey,
            utcNow,
            cancellationToken);

        var leagueProgress = LeagueRules.BuildProgress(progress.Points, seasonKey);
        leagueProgress.PendingPromotion = LeagueRules.BuildPendingPromotion(
            progress.AnnouncedLeagueRank,
            leagueProgress.Rank);
        var leagueQuery = _context.UserLeagueProgresses
            .AsNoTracking()
            .Where(p =>
                p.SeasonKey == seasonKey &&
                p.Points >= leagueProgress.MinPoints);

        if (leagueProgress.MaxPoints.HasValue)
        {
            leagueQuery = leagueQuery.Where(p => p.Points < leagueProgress.MaxPoints.Value);
        }

        var leagueUserCount = await leagueQuery.CountAsync(cancellationToken);
        leagueProgress.LeagueUserCount = Math.Max(1, leagueUserCount);
        leagueProgress.LeaderboardRank = await leagueQuery
            .CountAsync(p => p.Points > leagueProgress.Points, cancellationToken) + 1;

        leagueProgress.Leaderboard = await BuildLeaderboardAsync(
            leagueQuery,
            request.UserId,
            leagueProgress,
            DefaultDisplayNames.GetValueOrDefault(request.Locale)
                ?? DefaultDisplayNames[LocaleRules.Default],
            cancellationToken);

        return leagueProgress;
    }

    /// <summary>
    /// Adı olmayan oyuncunun sıralamadaki adı, okuyanın ana dilinde.
    /// Arnavutçası ana dili Arnavutça olan biri tarafından kontrol edilmeli.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> DefaultDisplayNames =
        new Dictionary<string, string>
        {
            ["tr"] = "Gökyüzü Gezgini",
            ["en"] = "Sky Traveler",
            ["sq"] = "Udhëtar i Qiellit",
        };

    private async Task<List<LeagueLeaderboardEntryResponse>> BuildLeaderboardAsync(
        IQueryable<UserLeagueProgress> leagueQuery,
        string userId,
        LeagueProgressResponse leagueProgress,
        string defaultDisplayName,
        CancellationToken cancellationToken)
    {
        const int maxEntries = 30;

        // Engellenen ve engelleyen kullanıcılar sıralamada görünmez; sıra
        // numaraları gerçek kalır (gizlenenler kadar fazla satır alınır).
        var hidden = await UserModerationSchemaHelper.HiddenUserIdsAsync(
            _context, userId, cancellationToken);

        var rows = await leagueQuery
            .OrderByDescending(p => p.Points)
            .ThenBy(p => p.UserId)
            .Take(maxEntries + hidden.Count)
            .Select(p => new { p.UserId, p.Points })
            .ToListAsync(cancellationToken);

        var userIds = rows.Select(r => r.UserId).Append(userId).Distinct().ToList();
        // Yalnız görünen ad; eski kayıtlardaki soyad gösterilmez.
        var names = await _context.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FirstName, u.ProfilePhoto })
            .ToDictionaryAsync(u => u.Id, cancellationToken);
        var premiumAvatars = await PremiumAvatars.ActiveAsync(_context, userIds, cancellationToken);

        var today = StreakRules.GetIstanbulDate(DateTime.UtcNow);
        var streaks = await _context.UserStreaks
            .AsNoTracking()
            .Where(s => userIds.Contains(s.UserId))
            .Select(s => new { s.UserId, s.CurrentStreak, s.LastActiveDate })
            .ToListAsync(cancellationToken);
        var liveStreaks = streaks
            .GroupBy(s => s.UserId)
            .ToDictionary(
                g => g.Key,
                g => g.Max(s => StreakRules.LiveStreak(s.CurrentStreak, s.LastActiveDate, today)));

        var entries = rows
            .Select((row, index) =>
            {
                names.TryGetValue(row.UserId, out var name);
                var displayName = (name?.FirstName ?? string.Empty).Trim();

                return new LeagueLeaderboardEntryResponse
                {
                    Rank = index + 1,
                    UserId = row.UserId,
                    DisplayName = string.IsNullOrWhiteSpace(displayName)
                        ? defaultDisplayName
                        : displayName,
                    Points = row.Points,
                    IsCurrentUser = row.UserId == userId,
                    ProfilePhotoUrl = _buildPhotoUrl(name?.ProfilePhoto, premiumAvatars, row.UserId),
                    StreakDays = liveStreaks.GetValueOrDefault(row.UserId),
                };
            })
            .Where(entry => !hidden.Contains(entry.UserId))
            .Take(maxEntries)
            .ToList();

        if (!entries.Any(e => e.IsCurrentUser))
        {
            names.TryGetValue(userId, out var currentUser);
            var currentDisplayName = (currentUser?.FirstName ?? string.Empty).Trim();

            entries.Add(new LeagueLeaderboardEntryResponse
            {
                Rank = leagueProgress.LeaderboardRank ?? entries.Count + 1,
                UserId = userId,
                DisplayName = string.IsNullOrWhiteSpace(currentDisplayName)
                    ? defaultDisplayName
                    : currentDisplayName,
                Points = leagueProgress.Points,
                IsCurrentUser = true,
                ProfilePhotoUrl = _buildPhotoUrl(currentUser?.ProfilePhoto, premiumAvatars, userId),
                StreakDays = liveStreaks.GetValueOrDefault(userId),
            });
        }

        return entries;
    }
}

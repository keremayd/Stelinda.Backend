namespace Service.DataTransferObjects.Responses;

public class LeagueLeaderboardEntryResponse
{
    public int Rank { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public int Points { get; set; }
    public bool IsCurrentUser { get; set; }
    public string? ProfilePhotoUrl { get; set; }

    /// <summary>Süren seri (gün); seri yoksa ya da bırakılmışsa 0 (bkz. <c>StreakRules.LiveStreak</c>).</summary>
    public int StreakDays { get; set; }
}

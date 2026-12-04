namespace Service.DataTransferObjects.Responses;

public class UpdateDisplayNameResponse
{
    /// <summary>Kaydedilen ad, sadeleştirilmiş hâliyle (fazla boşluklar atılmış).</summary>
    public string DisplayName { get; set; } = string.Empty;
}

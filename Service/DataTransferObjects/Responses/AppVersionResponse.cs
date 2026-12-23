namespace Service.DataTransferObjects.Responses;

/// <summary>`GET api/app/version`: platformlara göre en düşük sürüm (boşsa sınır yok).</summary>
public class AppVersionResponse
{
    public string? IosMinimum { get; set; }

    public string? AndroidMinimum { get; set; }
}

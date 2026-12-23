namespace Service.DataTransferObjects.Requests.Authentication;

/// <summary>
/// Kayıt formu (multipart). Adı eskiden kalma: profil resmi 23 Ara 2026'dan
/// beri yalnız avatar, dosya alanı kalktı; eski istemcinin gönderdiği dosya
/// okunmaz.
/// </summary>
public class RegisterUserWithPhotoRequest
{
    public string UserNickname { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? PhoneNumber { get; set; }
    public ICollection<string> Roles { get; set; }
}
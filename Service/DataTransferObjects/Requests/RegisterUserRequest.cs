using System.ComponentModel.DataAnnotations;
using MediatR;
using Postgres.Models;
using Service.DataTransferObjects.Responses;

namespace Service.DataTransferObjects.Requests;

public class RegisterUserRequest: IRequest<RegisterUserResponse>
{
    public string UserNickname { get; set; } = string.Empty;
    [Required(ErrorMessage = "Username is required")]
    public string UserName { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? PhoneNumber { get; set; }
    public ICollection<string> Roles { get; set; }

    /// Kullanım analizi için hesabın nasıl açıldığı: email, google, apple.
    /// İstemciden gelmez; çağıran yazar.
    [System.Text.Json.Serialization.JsonIgnore]
    public string SignUpMethod { get; set; } = "email";
}
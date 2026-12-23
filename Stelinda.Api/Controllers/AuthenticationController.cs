using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AwsService.Abstractions;
using Common.Enums;
using Common.Exceptions;
using Common.Extensions;
using Google.Apis.Auth;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Service.DataTransferObjects.Requests;
using Service.DataTransferObjects.Requests.Authentication;
using Service.DataTransferObjects.Responses;
using Service.Handlers.Commands;
using Service.Helpers;

namespace Stelinda.Api.Controllers;

[ApiController]
[Route("api/authentication")]
// Giriş uçları oturumsuz çağrılır; IP başına deneme sınırı var (Program.cs).
[AllowAnonymous]
[EnableRateLimiting("authentication")]
public class AuthenticationController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly IAwsService _amazonService;

    /// <summary>
    /// Kabul edilen Google OAuth istemcileri (kimlik belirtecinin <c>aud</c>
    /// alanı). Önceden denetlenmiyordu: başka bir uygulama için alınmış
    /// Google belirteci de kabul ediliyordu.
    /// </summary>
    private readonly string[] _googleClientIds;

    public AuthenticationController(IMediator mediator, IAwsService amazonService, IConfiguration configuration)
    {
        _mediator = mediator;
        _amazonService = amazonService;
        _googleClientIds = configuration.GetSection("Google:ClientIds").Get<string[]>() ?? Array.Empty<string>();
    }

    /// <summary>
    /// Kayıt oturumsuz çağrılır; uygulama formu multipart gönderiyor. Profil
    /// resmi yalnız avatar (23 Ara 2026): fotoğraf alınmaz, yeni hesaba
    /// kimliğinden türeyen bir avatar düşer (<see cref="AvatarCatalog.DefaultFor"/>).
    /// </summary>
    [HttpPost("register")]
    public async Task<ActionResult<ApiResponse<RegisterUserResponse>>> RegisterUser([FromForm] RegisterUserWithPhotoRequest  request)
    {
        // Tek alan: görünen ad (4 Ara 2026). Eski uygulama soyadı da
        // gönderiyor; saklanmaz, ligde yalnız görünen ad görünür.
        var name = DisplayNameRules.Require(request.FirstName);
        var slug = DisplayNameRules.Slug(name, request.Email);

        var registerUserRequest = new RegisterUserRequest()
        {
            UserNickname = slug,
            UserName= slug,
            FirstName = name,
            LastName  = string.Empty,
            Password  =  request.Password,
            Email = request.Email,
            PhoneNumber = request.PhoneNumber,
            // Anonim kayıt isteği rol seçemez.
            Roles = new List<string> { "User" },
        };
        
        var response = await _mediator.Send(registerUserRequest);

        return Ok(new ApiResponse<RegisterUserResponse>()
        {
            Data = new RegisterUserResponse()
            {
                User = response.User,
                // Uygulama kayıttan sonra giriş yapıp resmi oradan alıyor.
                SignedUrl = _amazonService.GeneratePreSignedUrl(
                    AvatarCatalog.DefaultFor(response.User!.Id), BucketType.ProfilePhotos)
            },
            Message = "User başarıyla oluşturuldu."
        });
    }

    [HttpPost("login")]
    public async Task<ActionResult<ApiResponse<AuthenticateResponse>>> Authenticate([FromBody] ValidateUserRequest request)
    {
        var validateUserResponse = await _mediator.Send(new ValidateUserRequest() { Email = request.Email, Password = request.Password });

        // Google ve Apple girişleriyle aynı oturum.
        return Ok(new ApiResponse<AuthenticateResponse>()
        {
            Data = await SessionFor(validateUserResponse.User)
        });
    }
    
    [HttpPost("google-login")]
    public async Task<ActionResult<ApiResponse<AuthenticateResponse>>> GoogleLogin([FromBody] ValidateUserByEmailRequest request)
    {
        // 1. Google belirtecini doğrula: imza, süre ve bu uygulamanın istemcisi.
        // İstemci yapılandırılmadıysa Google girişi kapalı (fail-closed).
        if (_googleClientIds.Length == 0) return Unauthorized();
        if (string.IsNullOrWhiteSpace(request.IdToken)) return Unauthorized();
        GoogleJsonWebSignature.Payload payload;
        try
        {
            payload = await GoogleJsonWebSignature.ValidateAsync(request.IdToken,
                new GoogleJsonWebSignature.ValidationSettings { Audience = _googleClientIds });
        }
        // Biçimi bozuk belirteç (base64 ya da JSON değil) kütüphaneden
        // InvalidJwtException olarak gelmiyor; o da geçersiz belirteçtir, 500 değil.
        catch (Exception ex) when (ex is InvalidJwtException or FormatException or ArgumentException
                                       or Newtonsoft.Json.JsonException)
        {
            return Unauthorized();
        }

        // 2.1 Email ile kullanıcı var mı kontrol et
        var getUserByEmailResponse = await _mediator.Send(new GetUserByEmailRequest { Email = payload.Email });
        
        if (getUserByEmailResponse.User == null)
        {
            // 2.2 Kayıt işlemi
            // Google hesabındaki adın yalnız ilk kısmı görünen ad olur; soyad saklanmaz.
            var name = DisplayNameRules.FromProvider(payload.GivenName, payload.Name);
            var slug = DisplayNameRules.Slug(name, payload.Email);
            
            var registeredUser = await _mediator.Send(new RegisterUserRequest() { Email = payload.Email, UserName = slug, FirstName = name, LastName = string.Empty, UserNickname = slug , Roles = new List<string>(){"User"}, SignUpMethod = "google" });

            // Google hesabının fotoğrafı alınmaz (23 Ara 2026): profil resmi
            // yalnız avatar, yeni hesaba varsayılan avatar düşer.
            getUserByEmailResponse.User = registeredUser.User;
        }

        // 3–4. Rank, token ve fotoğraf
        return Ok(new ApiResponse<AuthenticateResponse>
        {
            Data = await SessionFor(getUserByEmailResponse.User)
        });
    }

    /// <summary>
    /// Apple ile giriş: token sunucuda doğrulanır, hesap bulunur, bağlanır ya da
    /// açılır (bkz. <see cref="AppleLoginCommandHandler"/>).
    /// </summary>
    [HttpPost("apple-login")]
    public async Task<ActionResult<ApiResponse<AuthenticateResponse>>> AppleLogin([FromBody] AppleLoginRequest request)
    {
        var response = await _mediator.Send(request);

        return Ok(new ApiResponse<AuthenticateResponse>
        {
            Data = await SessionFor(response.User)
        });
    }

    /// <summary>
    /// Girişlerin ortak sonu: sıralama, oturum anahtarları ve imzalı profil
    /// resmi adresi (avatar; premium avatar seçiliyse ve premium sürüyorsa o).
    /// </summary>
    private async Task<AuthenticateResponse> SessionFor(Postgres.Models.User user)
    {
        var userRank = await _mediator.Send(new GetRankByUserIdRequest() { UserId = user.Id });

        var createTokenResponse = await _mediator.Send(new CreateTokenRequest
        {
            Id = user.Id,
            Password = null,
            PopulateExp = true
        });

        // Seçimi olmayan hesaba varsayılan avatar düşer (22 Ara 2026; önceden
        // adres boş dönüyor, baş harfler görünüyordu).
        var avatar = await _mediator.Send(new GetAvatarStateRequest { UserId = user.Id });
        var photoSignedUrl = _amazonService.GeneratePreSignedUrl(
            avatar.CurrentKey, BucketType.ProfilePhotos);

        return new AuthenticateResponse
        {
            UserId = user.Id,
            FirstName = user.FirstName!,
            LastName = string.Empty,
            DisplayName = user.DisplayName,
            ProfilePhotoUrl = photoSignedUrl,
            UserName = user.UserName!,
            UserNickname = user.UserNickname,
            UserRank = userRank,
            AccessToken = createTokenResponse.AccessToken,
            RefreshToken = createTokenResponse.RefreshToken
        };
    }

    [HttpPost("refresh")]
    public async Task<ActionResult<ApiResponse<CreateTokenResponse>>> Refresh([FromBody] TokenDto tokenDto)
    {
        var refreshTokenResponse = await _mediator.Send(new RefreshTokenRequest() { AccessToken = tokenDto.AccessToken, RefreshToken = tokenDto.RefreshToken});

        var createTokenResponse = await _mediator.Send(new CreateTokenRequest() { Id = refreshTokenResponse.Id, Password = refreshTokenResponse.PasswordHash, PopulateExp = false});

        return Ok(new ApiResponse<CreateTokenResponse>()
        {
            Data = createTokenResponse
        });
    }
}

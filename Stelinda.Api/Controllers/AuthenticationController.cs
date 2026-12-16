using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AwsService.Abstractions;
using Common.Enums;
using Common.Exceptions;
using Common.Extensions;
using Common.Helper;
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
using Stelinda.Api.Media;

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
    /// Kayıtta gelen fotoğrafın üst sınırı. Uygulama kayıtta hazır
    /// görsellerden birini yolluyor (3–5,5 MB); yükleme ucunun 5 MB'ı onları
    /// reddederdi.
    /// </summary>
    private const long MaxRegisterPhotoBytes = 8 * 1024 * 1024;

    /// <summary>
    /// Kayıt oturumsuz çağrılır: fotoğraf isteğe bağlı, geldiyse kullanıcı
    /// açılmadan önce denetlenir ve temizlenir (<see cref="ProfilePhotoSanitizer"/>).
    /// Önceden her dosya, istemcinin söylediği uzantı ve türle saklanıyordu;
    /// fotoğrafsız istek de 500 veriyordu.
    /// </summary>
    [HttpPost("register")]
    [RequestSizeLimit(MaxRegisterPhotoBytes + 64 * 1024)]
    public async Task<ActionResult<ApiResponse<RegisterUserResponse>>> RegisterUser([FromForm] RegisterUserWithPhotoRequest  request)
    {
        ProfilePhotoSanitizer.Result? photo = null;
        if (request.File is { Length: > 0 } file)
        {
            if (file.Length > MaxRegisterPhotoBytes)
                return BadRequest(new ApiResponse<string> { Message = "Fotoğraf en çok 8 MB olabilir." });
            photo = await ProfilePhotoSanitizer.SanitizeAsync(file, HttpContext.RequestAborted);
            if (photo is null)
                return BadRequest(new ApiResponse<string> { Message = "Yalnız JPEG ya da PNG fotoğraf yüklenebilir." });
        }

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

        var photoSignedUrl = string.Empty;
        if (photo is not null)
        {
            var key = $"profile-photos/{response.User!.Id}/profile{photo.Extension}";
            using (var stream = new MemoryStream(photo.Bytes, writable: false))
            {
                await _amazonService.UploadFileAsync(key, stream, photo.ContentType);
            }
            await _mediator.Send(new UploadPhotoByIdRequest() { Id = response.User!.Id, PhotoUrl = key });
            photoSignedUrl = _amazonService.GeneratePreSignedUrl(key, BucketType.ProfilePhotos);
        }

        return Ok(new ApiResponse<RegisterUserResponse>()
        {
            Data = new RegisterUserResponse()
            {
                User = response.User,
                SignedUrl = photoSignedUrl
            },
            Message = "User başarıyla oluşturuldu."
        });
    }

    [HttpPost("login")]
    public async Task<ActionResult<ApiResponse<AuthenticateResponse>>> Authenticate([FromBody] ValidateUserRequest request)
    {
        var validateUserResponse = await _mediator.Send(new ValidateUserRequest() { Email = request.Email, Password = request.Password });

        // Google ve Apple girişleriyle aynı oturum; fotoğrafı olmayan hesapta
        // adres boş döner (önceden boş anahtarı imzalamaya çalışıyordu).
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
            
            // 2.3 Profil fotoğrafı Google'dan; yoksa ya da inmezse hesap
            // fotoğrafsız açılır (önceden 500 veriyordu, hesap yarım kalıyordu).
            await TryCopyGooglePhotoAsync(payload.Picture, registeredUser.User!.Id);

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
    /// Sosyal girişlerin ortak sonu: sıralama, oturum anahtarları ve imzalı
    /// fotoğraf adresi. Apple ile açılan hesabın fotoğrafı yok; Google ile de
    /// girebildiği için (e-posta eşleşmesi) adres boşsa imzalanmaz.
    /// </summary>
    private async Task TryCopyGooglePhotoAsync(string? pictureUrl, string userId)
    {
        if (string.IsNullOrWhiteSpace(pictureUrl)) return;
        try
        {
            await using var stream = await ImageHelper.DownloadImageFromUrlAsync(pictureUrl);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            var photo = ProfilePhotoSanitizer.Sanitize(buffer.ToArray());
            if (photo is null) return;

            var key = $"profile-photos/{userId}/profile{photo.Extension}";
            using (var upload = new MemoryStream(photo.Bytes, writable: false))
            {
                await _amazonService.UploadFileAsync(key, upload, photo.ContentType);
            }
            await _mediator.Send(new UploadPhotoByIdRequest() { Id = userId, PhotoUrl = key });
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // Fotoğraf inmezse hesap fotoğrafsız kalır; baş harfler görünür.
        }
    }

    private async Task<AuthenticateResponse> SessionFor(Postgres.Models.User user)
    {
        var userRank = await _mediator.Send(new GetRankByUserIdRequest() { UserId = user.Id });

        var createTokenResponse = await _mediator.Send(new CreateTokenRequest
        {
            Id = user.Id,
            Password = null,
            PopulateExp = true
        });

        var photoSignedUrl = string.IsNullOrEmpty(user.ProfilePhoto)
            ? string.Empty
            : _amazonService.GeneratePreSignedUrl(user.ProfilePhoto, BucketType.ProfilePhotos);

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

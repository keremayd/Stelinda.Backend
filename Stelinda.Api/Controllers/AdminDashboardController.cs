using System.Security.Cryptography;
using System.Text;
using Common.Options;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Service.DataTransferObjects.Requests;
using Service.DataTransferObjects.Responses;

namespace Stelinda.Api.Controllers;

/// <summary>
/// Yönetim panelinin sayıları (stelinda.com/admin, 21 Ara 2026). Yalnız
/// sitenin Worker'ı çağırır; paneli açan kişiyi Worker Google ile doğrular.
///
/// Kimlik: JWT değil, `X-Stelinda-Admin-Key` başlığı
/// (AdminDashboardOptions.Key, Secret Manager'da `admin-dashboard-key`).
/// Anahtar yapılandırılmamışsa uç kapalıdır (503). Cevapta sayılar ve
/// 22 Ara 2026'dan beri kişi listeleri (yalnız görünen ad ve @kullanıcı adı)
/// var; önbelleğe alınmaz.
/// </summary>
[ApiController]
[AllowAnonymous]
[EnableRateLimiting("authentication")]
[Route("api/admin")]
public class AdminDashboardController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly AdminDashboardOptions _options;

    public AdminDashboardController(IMediator mediator, IOptions<AdminDashboardOptions> options)
    {
        _mediator = mediator;
        _options = options.Value;
    }

    [HttpGet("dashboard")]
    public async Task<ActionResult<ApiResponse<AdminDashboardResponse>>> Dashboard(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.Key)) return StatusCode(StatusCodes.Status503ServiceUnavailable);

        var provided = Request.Headers["X-Stelinda-Admin-Key"].ToString();
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(provided), Encoding.UTF8.GetBytes(_options.Key)))
        {
            return Unauthorized();
        }

        Response.Headers.CacheControl = "no-store";
        var response = await _mediator.Send(new GetAdminDashboardRequest(), cancellationToken);
        return Ok(new ApiResponse<AdminDashboardResponse> { Data = response });
    }
}

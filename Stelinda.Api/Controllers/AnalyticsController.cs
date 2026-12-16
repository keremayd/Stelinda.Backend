using System.Security.Cryptography;
using System.Text;
using Common.Options;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Service.DataTransferObjects.Requests;
using Service.DataTransferObjects.Responses;

namespace Stelinda.Api.Controllers;

/// <summary>
/// Kullanım analizinin günlük özeti (`daily_totals`): Cloud Scheduler işi
/// `stelinda-daily-metrics` her gece 23:58'de (İstanbul) çağırır.
///
/// Kimlik: JWT değil, `X-Stelinda-Cron-Key` başlığı (AnalyticsOptions.CronKey,
/// Secret Manager'da `analytics-cron-key`). Anahtar yapılandırılmamışsa uç
/// kapalıdır (503).
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/analytics")]
public class AnalyticsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly AnalyticsOptions _options;

    public AnalyticsController(IMediator mediator, IOptions<AnalyticsOptions> options)
    {
        _mediator = mediator;
        _options = options.Value;
    }

    [HttpPost("daily-snapshot")]
    public async Task<ActionResult<ApiResponse<DailySnapshotResponse>>> DailySnapshot(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.CronKey)) return StatusCode(StatusCodes.Status503ServiceUnavailable);

        var provided = Request.Headers["X-Stelinda-Cron-Key"].ToString();
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(provided), Encoding.UTF8.GetBytes(_options.CronKey)))
        {
            return Unauthorized();
        }

        var response = await _mediator.Send(new SendDailySnapshotRequest(), cancellationToken);
        return Ok(new ApiResponse<DailySnapshotResponse> { Data = response });
    }
}

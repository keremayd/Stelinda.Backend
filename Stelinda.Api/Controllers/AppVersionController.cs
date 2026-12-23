using Common.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Service.DataTransferObjects.Responses;

namespace Stelinda.Api.Controllers;

/// <summary>
/// Uygulamanın en düşük sürümü (AppVersionOptions). Oturum istemez: giriş
/// ekranındaki eski sürüm de sorabilmeli. Veritabanına dokunmaz.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/app")]
public class AppVersionController : ControllerBase
{
    private readonly AppVersionOptions _options;

    public AppVersionController(IOptionsMonitor<AppVersionOptions> options)
    {
        _options = options.CurrentValue;
    }

    [HttpGet("version")]
    public ActionResult<ApiResponse<AppVersionResponse>> Get()
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(new ApiResponse<AppVersionResponse>
        {
            Data = new AppVersionResponse
            {
                IosMinimum = Blank(_options.IosMinimum),
                AndroidMinimum = Blank(_options.AndroidMinimum),
            },
        });
    }

    private static string? Blank(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

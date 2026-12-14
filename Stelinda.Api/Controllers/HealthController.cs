using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Stelinda.Api.Controllers;

/// <summary>
/// Sunucuyu sıcak tutmak için: Cloud Scheduler 5 dakikada bir buraya istek
/// atar, Cloud Run boşta kalan örneği kapatmaz (soğuk açılış ~5,5 sn,
/// 14 Ara 2026 ölçümü). Veritabanına bilerek dokunmaz: Neon'u da uyanık
/// tutsaydı ücretsiz planın aylık 100 CU-saati ayın ~17. gününde biterdi ve
/// veritabanı ay sonuna kadar dururdu.
///
/// Yol "z" ile bitmemeli; Cloud Run öyle yolları kendine ayırıyor (healthz).
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/health")]
public class HealthController : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => NoContent();
}

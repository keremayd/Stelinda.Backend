using System.Net.Http.Json;
using Common.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Service.Helpers;

/// <summary>Sunucunun PostHog'a göndereceği bir olay.</summary>
public sealed record AnalyticsEvent(string Name, IReadOnlyDictionary<string, object?> Properties);

/// <summary>
/// Sunucudan PostHog'a olay gönderir (bkz. <see cref="AnalyticsOptions"/>).
///
/// Olaylar kimliksiz: hepsi tek sabit kimlikle (`stelinda-server`), kişi
/// profili açılmadan (`$process_person_profile: false`). Uygulamadaki rastgele
/// kurulum kimlikleriyle birleşmez; yalnız sayılır.
///
/// Gönderim isteğin içinde beklenir (en çok 3 sn): Cloud Run işlemciyi yalnız
/// istek sürerken verir, arkada bırakılan gönderim kaybolabilirdi. Hata
/// isteği bozmaz, loga yazılır.
/// </summary>
public sealed class ServerAnalytics
{
    public const string DistinctId = "stelinda-server";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };

    private readonly AnalyticsOptions _options;
    private readonly ILogger<ServerAnalytics> _logger;

    public ServerAnalytics(IOptions<AnalyticsOptions> options, ILogger<ServerAnalytics> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public bool Enabled => _options.CanSend;

    public Task CaptureAsync(
        string eventName,
        IReadOnlyDictionary<string, object?>? properties = null,
        CancellationToken cancellationToken = default) =>
        CaptureAsync(new[] { new AnalyticsEvent(eventName, properties ?? new Dictionary<string, object?>()) },
            cancellationToken);

    public async Task CaptureAsync(IEnumerable<AnalyticsEvent> events, CancellationToken cancellationToken = default)
    {
        if (!_options.CanSend) return;
        var batch = events.Select(e =>
        {
            var properties = new Dictionary<string, object?>(e.Properties)
            {
                ["$process_person_profile"] = false,
                ["$lib"] = "stelinda-api",
                ["source"] = "server",
            };
            return new Dictionary<string, object?>
            {
                ["event"] = e.Name,
                ["distinct_id"] = DistinctId,
                ["properties"] = properties,
                ["timestamp"] = DateTime.UtcNow.ToString("O"),
            };
        }).ToList();
        if (batch.Count == 0) return;

        try
        {
            var url = _options.PostHogHost.TrimEnd('/') + "/batch/";
            using var response = await Http.PostAsJsonAsync(url, new Dictionary<string, object?>
            {
                ["api_key"] = _options.PostHogProjectToken,
                ["batch"] = batch,
            }, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("PostHog olayı gönderilemedi: {Status}", (int)response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning("PostHog olayı gönderilemedi: {Error}", ex.GetType().Name);
        }
    }
}

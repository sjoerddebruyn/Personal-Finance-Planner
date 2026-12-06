using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace FinanceApp.Services.MarketData;

// Talks to Finnhub's free /quote endpoint (US stocks and ETFs, 60 calls per minute).
// Docs: https://finnhub.io/docs/api/quote
public class FinnhubQuoteProvider : IStockQuoteProvider
{
    private readonly HttpClient _http;
    private readonly ILogger<FinnhubQuoteProvider> _log;
    private readonly string? _apiKey;

    // HttpClient is handed to us by IHttpClientFactory (see Program.cs). The factory reuses
    // network connections, which a "new HttpClient()" per request would not.
    public FinnhubQuoteProvider(HttpClient http, IOptions<MarketDataOptions> options, ILogger<FinnhubQuoteProvider> log)
    {
        _http = http;
        _log = log;
        _apiKey = options.Value.FinnhubApiKey;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_apiKey);

    public async Task<StockQuote?> GetQuoteAsync(string symbol, CancellationToken ct = default)
    {
        if (!IsConfigured) return null;

        // The key goes in a header rather than the URL, so it doesn't end up in logs.
        using var request = new HttpRequestMessage(HttpMethod.Get, $"quote?symbol={Uri.EscapeDataString(symbol)}");
        request.Headers.Add("X-Finnhub-Token", _apiKey);

        try
        {
            using var response = await _http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                // 401 = bad key, 429 = too many calls this minute.
                _log.LogWarning("Finnhub quote for {Symbol} failed with {Status}", symbol, (int)response.StatusCode);
                return null;
            }

            var body = await response.Content.ReadFromJsonAsync<FinnhubQuote>(ct);
            // Finnhub answers an unknown ticker with all zeros instead of an error.
            if (body == null || body.Current <= 0) return null;

            var asOf = body.Timestamp > 0 ? DateTimeOffset.FromUnixTimeSeconds(body.Timestamp).UtcDateTime : DateTime.UtcNow;
            return new StockQuote(symbol, body.Current, body.PreviousClose, asOf);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            _log.LogWarning(ex, "Finnhub quote for {Symbol} failed", symbol);
            return null;
        }
    }

    // Shape of Finnhub's JSON. The short names are theirs: c = current, pc = previous close,
    // t = time of the last trade in Unix seconds.
    private sealed class FinnhubQuote
    {
        [JsonPropertyName("c")] public decimal Current { get; set; }
        [JsonPropertyName("pc")] public decimal PreviousClose { get; set; }
        [JsonPropertyName("t")] public long Timestamp { get; set; }
    }
}

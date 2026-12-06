namespace FinanceApp.Services.MarketData;

// A price snapshot for one ticker. PreviousClose lets us show today's change.
public record StockQuote(string Symbol, decimal Price, decimal PreviousClose, DateTime AsOf)
{
    public decimal DayChange => Price - PreviousClose;
    public decimal DayChangePercent => PreviousClose == 0 ? 0 : DayChange / PreviousClose * 100;
}

// Anything that can look up a price. The app only talks to this interface, so the data
// source (Finnhub today) can be swapped for another one, or for a fake one in tests,
// without touching the pages.
public interface IStockQuoteProvider
{
    // False when the provider can't be used, e.g. no API key is configured.
    bool IsConfigured { get; }

    // Returns null when the ticker is unknown or the service can't be reached.
    Task<StockQuote?> GetQuoteAsync(string symbol, CancellationToken ct = default);
}

// Settings read from configuration, section "MarketData".
// The API key belongs in user-secrets or an environment variable, never in appsettings.json:
//   dotnet user-secrets set "MarketData:FinnhubApiKey" "your-key"   (run inside FinanceApp/)
public class MarketDataOptions
{
    public const string Section = "MarketData";
    public string? FinnhubApiKey { get; set; }
    // Where Finnhub lives. Only changed to point at a local fake service when testing.
    public string FinnhubBaseUrl { get; set; } = "https://finnhub.io/api/v1/";
    // How long a fetched price is reused before asking the service again.
    public int CacheMinutes { get; set; } = 5;
}

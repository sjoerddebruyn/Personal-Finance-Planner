using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace FinanceApp.Services.MarketData;

// What the pages use. Adds two things on top of the provider:
//  1. A short in-memory cache, so reloading a page doesn't spend free API calls.
//  2. Clean-up of ticker input (" vti " -> "VTI").
public class StockQuoteService
{
    private readonly IStockQuoteProvider _provider;
    private readonly IMemoryCache _cache;
    private readonly TimeSpan _cacheFor;

    public StockQuoteService(IStockQuoteProvider provider, IMemoryCache cache, IOptions<MarketDataOptions> options)
    {
        _provider = provider;
        _cache = cache;
        _cacheFor = TimeSpan.FromMinutes(Math.Max(1, options.Value.CacheMinutes));
    }

    public bool LivePricesEnabled => _provider.IsConfigured;

    public static string Normalize(string symbol) => symbol.Trim().ToUpperInvariant();

    public async Task<StockQuote?> GetQuoteAsync(string symbol, bool forceRefresh = false, CancellationToken ct = default)
    {
        symbol = Normalize(symbol);
        var key = "quote:" + symbol;
        if (!forceRefresh && _cache.TryGetValue(key, out StockQuote? cached)) return cached;

        var quote = await _provider.GetQuoteAsync(symbol, ct);
        // Only successes are cached, so a failed call is retried on the next page load.
        if (quote != null) _cache.Set(key, quote, _cacheFor);
        return quote;
    }

    // Looks up several tickers at once (one call each, run side by side) and returns the
    // ones that worked, keyed by symbol.
    public async Task<Dictionary<string, StockQuote>> GetQuotesAsync(IEnumerable<string> symbols, bool forceRefresh = false, CancellationToken ct = default)
    {
        var distinct = symbols.Select(Normalize).Distinct().ToList();
        var results = await Task.WhenAll(distinct.Select(s => GetQuoteAsync(s, forceRefresh, ct)));
        return results.Where(q => q != null).ToDictionary(q => q!.Symbol, q => q!);
    }
}

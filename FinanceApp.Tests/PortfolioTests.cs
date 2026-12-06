using System.Net;
using System.Text;
using FinanceApp.Models;
using FinanceApp.Services;
using FinanceApp.Services.MarketData;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinanceApp.Tests;

public class PortfolioTests
{
    private static Holding Vti(decimal qty = 10m, decimal cost = 200m, decimal? price = 250m, decimal? prevClose = null, int accountId = 1) =>
        new() { Symbol = "VTI", Quantity = qty, AverageCost = cost, LastPrice = price, PreviousClose = prevClose, AccountId = accountId };

    [Fact]
    public void Value_cost_and_gain_follow_shares_times_price()
    {
        var h = Vti();
        Assert.Equal(2500m, Portfolio.MarketValue(h));
        Assert.Equal(2000m, Portfolio.CostBasis(h));
        Assert.Equal(500m, Portfolio.Gain(h));
        Assert.Equal(25m, Portfolio.GainPercent(h));
    }

    [Fact]
    public void Without_a_price_the_holding_is_valued_at_cost()
    {
        var h = Vti(price: null);
        Assert.Equal(2000m, Portfolio.MarketValue(h));
        Assert.Equal(0m, Portfolio.Gain(h));
    }

    [Fact]
    public void Day_change_needs_previous_close()
    {
        Assert.Null(Portfolio.DayChange(Vti()));
        Assert.Equal(-30m, Portfolio.DayChange(Vti(price: 250m, prevClose: 253m)));
    }

    [Fact]
    public void SyncBalance_sets_cash_plus_holdings_for_that_account_only()
    {
        var account = new Account { Id = 1, AccountType = "Investment", Balance = 99m, Cash = 100m };
        Portfolio.SyncBalance(account, new[] { Vti(), Vti(qty: 1m, price: 50m, accountId: 2) });
        Assert.Equal(2600m, account.Balance);
    }

    [Fact]
    public void SyncBalance_leaves_accounts_without_holdings_alone()
    {
        var account = new Account { Id = 1, AccountType = "Investment", Balance = 1234m };
        Portfolio.SyncBalance(account, Array.Empty<Holding>());
        Assert.Equal(1234m, account.Balance);
    }

    [Theory]
    [InlineData("Investment", true)]
    [InlineData("Retirement", true)]
    [InlineData("Savings", false)]
    public void Only_investment_accounts_hold_stocks(string type, bool expected) =>
        Assert.Equal(expected, Portfolio.CanHoldInvestments(type));
}

public class StockQuoteServiceTests
{
    private sealed class FakeProvider : IStockQuoteProvider
    {
        public int Calls;
        public bool IsConfigured => true;
        public Task<StockQuote?> GetQuoteAsync(string symbol, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(symbol == "NOPE" ? null : new StockQuote(symbol, 100m, 98m, DateTime.UtcNow));
        }
    }

    private static StockQuoteService Service(FakeProvider p) =>
        new(p, new MemoryCache(new MemoryCacheOptions()), Options.Create(new MarketDataOptions()));

    [Fact]
    public async Task Quotes_are_cached_and_symbols_normalised()
    {
        var p = new FakeProvider();
        var s = Service(p);
        var first = await s.GetQuoteAsync(" vti ");
        var second = await s.GetQuoteAsync("VTI");
        Assert.Equal("VTI", first!.Symbol);
        Assert.Same(first, second);
        Assert.Equal(1, p.Calls);

        await s.GetQuoteAsync("VTI", forceRefresh: true);
        Assert.Equal(2, p.Calls);
    }

    [Fact]
    public async Task Failed_lookups_are_not_cached_and_are_left_out()
    {
        var p = new FakeProvider();
        var s = Service(p);
        var quotes = await s.GetQuotesAsync(new[] { "aapl", "NOPE", "AAPL" });
        Assert.Single(quotes);
        Assert.True(quotes.ContainsKey("AAPL"));
        await s.GetQuoteAsync("NOPE");
        Assert.Equal(3, p.Calls); // AAPL once, NOPE twice
    }

    [Fact]
    public void Day_change_percent_is_relative_to_previous_close() =>
        Assert.Equal(2m, new StockQuote("X", 102m, 100m, DateTime.UtcNow).DayChangePercent);
}

public class FinnhubQuoteProviderTests
{
    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Last;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static (FinnhubQuoteProvider, StubHandler) Provider(HttpStatusCode status, string body, string? key = "test-key")
    {
        var handler = new StubHandler(status, body);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://finnhub.io/api/v1/") };
        var opts = Options.Create(new MarketDataOptions { FinnhubApiKey = key });
        return (new FinnhubQuoteProvider(http, opts, NullLogger<FinnhubQuoteProvider>.Instance), handler);
    }

    [Fact]
    public async Task Parses_a_quote_and_sends_the_key_as_a_header()
    {
        var (p, h) = Provider(HttpStatusCode.OK, """{"c":261.74,"d":1.2,"dp":0.46,"h":263,"l":259,"o":260,"pc":260.54,"t":1733500800}""");
        var q = await p.GetQuoteAsync("AAPL");
        Assert.NotNull(q);
        Assert.Equal(261.74m, q!.Price);
        Assert.Equal(260.54m, q.PreviousClose);
        Assert.Equal("test-key", h.Last!.Headers.GetValues("X-Finnhub-Token").Single());
        Assert.DoesNotContain("test-key", h.Last.RequestUri!.ToString());
    }

    [Fact]
    public async Task Unknown_ticker_comes_back_as_zeros_and_returns_null()
    {
        var (p, _) = Provider(HttpStatusCode.OK, """{"c":0,"d":null,"dp":null,"h":0,"l":0,"o":0,"pc":0,"t":0}""");
        Assert.Null(await p.GetQuoteAsync("ZZZZ"));
    }

    [Fact]
    public async Task Rate_limit_returns_null()
    {
        var (p, _) = Provider(HttpStatusCode.TooManyRequests, """{"error":"API limit reached"}""");
        Assert.Null(await p.GetQuoteAsync("AAPL"));
    }

    [Fact]
    public async Task Without_a_key_nothing_is_called()
    {
        var (p, h) = Provider(HttpStatusCode.OK, "{}", key: "");
        Assert.False(p.IsConfigured);
        Assert.Null(await p.GetQuoteAsync("AAPL"));
        Assert.Null(h.Last);
    }
}

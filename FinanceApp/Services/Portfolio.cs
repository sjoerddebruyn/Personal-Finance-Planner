using FinanceApp.Models;
using FinanceApp.Services.MarketData;

namespace FinanceApp.Services;

// Investment math. Kept free of the database and web code so it is easy to unit test.
public static class Portfolio
{
    // Only these account types can hold stocks.
    public static readonly string[] InvestmentTypes = { "Investment", "Retirement" };
    public static bool CanHoldInvestments(string accountType) => InvestmentTypes.Contains(accountType);

    // What you paid in total.
    public static decimal CostBasis(Holding h) => h.Quantity * h.AverageCost;

    // What it is worth now. With no price yet we fall back to cost, so a new holding
    // neither inflates nor shrinks net worth until a price arrives.
    public static decimal MarketValue(Holding h) => h.Quantity * (h.LastPrice ?? h.AverageCost);

    public static decimal Gain(Holding h) => MarketValue(h) - CostBasis(h);

    public static decimal GainPercent(Holding h) => Percent(Gain(h), CostBasis(h));

    // Today's move in money terms; null if we don't know yesterday's close.
    public static decimal? DayChange(Holding h) =>
        h.LastPrice is decimal p && h.PreviousClose is decimal pc && pc > 0 ? (p - pc) * h.Quantity : null;

    public static decimal Percent(decimal part, decimal whole) => whole == 0 ? 0 : part / whole * 100;

    // Copy a fresh quote onto the holding.
    public static void ApplyQuote(Holding h, StockQuote q)
    {
        h.LastPrice = q.Price;
        h.PreviousClose = q.PreviousClose;
        h.PriceUpdatedAt = q.AsOf;
    }

    // The rest of the app (net worth, goals, forecast) reads Account.Balance. For an account
    // that holds stocks we keep that number in step: cash + market value of every holding.
    // Accounts without holdings are left alone, so their balance stays whatever you typed.
    public static void SyncBalance(Account account, IEnumerable<Holding> holdingsOfAccount)
    {
        var list = holdingsOfAccount.Where(h => h.AccountId == account.Id).ToList();
        if (list.Count == 0) return;
        account.Balance = Math.Round(account.Cash + list.Sum(MarketValue), 2);
    }
}

using FinanceApp.Data;
using FinanceApp.Models;
using FinanceApp.Services;
using FinanceApp.Services.MarketData;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Investments;

// One investment account with the holdings inside it, ready for the page to show.
public record InvestmentAccountView(Account Account, List<Holding> Holdings)
{
    public decimal MarketValue => Holdings.Sum(Portfolio.MarketValue);
    public decimal CostBasis => Holdings.Sum(Portfolio.CostBasis);
    public decimal Gain => MarketValue - CostBasis;
}

// A watchlist row: the saved ticker plus its quote, if we could get one.
public record WatchRow(WatchlistItem Item, StockQuote? Quote);

public class IndexModel : CustomerPageModel
{
    private readonly AppDbContext _db;
    private readonly StockQuoteService _quotes;

    // Dependency injection: ASP.NET Core creates the page and passes in the services
    // registered in Program.cs.
    public IndexModel(AppDbContext db, StockQuoteService quotes)
    {
        _db = db;
        _quotes = quotes;
    }

    public List<InvestmentAccountView> Accounts { get; set; } = new();
    public List<WatchRow> Watchlist { get; set; } = new();
    public bool LivePrices => _quotes.LivePricesEnabled;

    // Survives one redirect, so a handler can say what happened on the next page load.
    [TempData] public string? Message { get; set; }

    // The add form. Not [BindProperty]: only the AddHolding handler binds it (see its parameter),
    // so the other forms on this page don't trip over its validation rules.
    public HoldingInput NewHolding { get; set; } = new();
    public string? WatchError { get; set; }

    public IEnumerable<Holding> AllHoldings => Accounts.SelectMany(a => a.Holdings);
    public decimal TotalValue => AllHoldings.Sum(Portfolio.MarketValue);
    public decimal TotalCost => AllHoldings.Sum(Portfolio.CostBasis);
    public decimal TotalGain => TotalValue - TotalCost;
    public decimal TotalCash => Accounts.Where(a => a.Holdings.Count > 0).Sum(a => a.Account.Cash);
    public decimal? TotalDayChange =>
        AllHoldings.Any(h => Portfolio.DayChange(h) != null) ? AllHoldings.Sum(h => Portfolio.DayChange(h) ?? 0) : null;

    public SelectList AccountOptions => new(Accounts.Select(a => a.Account), nameof(Account.Id), nameof(Account.Name));

    public async Task OnGetAsync() => await LoadAsync(refreshPrices: true, forceRefresh: false);

    // "Refresh prices" button: skip the cache and ask the price service again.
    public async Task<IActionResult> OnPostRefreshAsync()
    {
        await LoadAsync(refreshPrices: true, forceRefresh: true);
        Message = LivePrices ? "Prices refreshed." : "Live prices are off, so there is nothing to refresh.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAddHoldingAsync([Bind(Prefix = nameof(NewHolding))] HoldingInput input)
    {
        NewHolding = input;
        var account = await _db.Accounts.FirstOrDefaultAsync(a => a.Id == input.AccountId && a.CustomerId == CustomerId);
        if (account == null || !Portfolio.CanHoldInvestments(account.AccountType))
        {
            ModelState.AddModelError("NewHolding.AccountId", "Pick one of your investment or retirement accounts.");
        }

        var symbol = StockQuoteService.Normalize(input.Symbol ?? "");
        StockQuote? quote = null;
        if (ModelState.IsValid && LivePrices)
        {
            quote = await _quotes.GetQuoteAsync(symbol);
            if (quote == null && input.ManualPrice == null)
            {
                ModelState.AddModelError("NewHolding.Symbol",
                    $"Couldn't find a price for {symbol}. Check the ticker (free prices cover US stocks and ETFs), or type the current price yourself.");
            }
        }

        if (!ModelState.IsValid)
        {
            await LoadAsync(refreshPrices: false, forceRefresh: false);
            return Page();
        }

        // Buying more of something you already hold in this account merges into one row.
        // The new average cost is weighted by shares:
        //   (old shares x old cost + new shares x new cost) / total shares
        var firstHolding = !await _db.Holdings.AnyAsync(h => h.AccountId == account!.Id);
        var typedBalance = account!.Balance;
        var holding = await _db.Holdings.FirstOrDefaultAsync(h => h.AccountId == account!.Id && h.Symbol == symbol);
        if (holding == null)
        {
            holding = new Holding { Symbol = symbol, AccountId = account!.Id, CustomerId = CustomerId };
            _db.Holdings.Add(holding);
        }
        var totalShares = holding.Quantity + input.Quantity!.Value;
        holding.AverageCost = (holding.Quantity * holding.AverageCost + input.Quantity.Value * input.AverageCost!.Value) / totalShares;
        holding.Quantity = totalShares;

        if (quote != null) Portfolio.ApplyQuote(holding, quote);
        else if (input.ManualPrice != null) SetManualPrice(holding, input.ManualPrice.Value);

        await SyncAccountAsync(account!);
        await _db.SaveChangesAsync();
        Message = $"Added {input.Quantity:0.######} {symbol} to {account!.Name}.";
        // The first holding switches the account from a typed balance to cash + holdings.
        // Say so, because the balance the person typed earlier is replaced.
        if (firstHolding && account.Cash == 0 && typedBalance != 0)
        {
            Message += $" Its balance is now worked out from cash + holdings instead of the {typedBalance:C} you typed. " +
                       "If part of that was cash, enter it under \"Cash not invested\".";
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteHoldingAsync(int id)
    {
        var holding = await _db.Holdings.Include(h => h.Account)
            .FirstOrDefaultAsync(h => h.Id == id && h.CustomerId == CustomerId);
        if (holding != null)
        {
            _db.Holdings.Remove(holding);
            await _db.SaveChangesAsync();
            var account = holding.Account;
            // With the last holding gone, only the cash is left in the account.
            if (!await _db.Holdings.AnyAsync(h => h.AccountId == account.Id)) account.Balance = account.Cash;
            else await SyncAccountAsync(account);
            await _db.SaveChangesAsync();
            Message = $"Removed {holding.Symbol} from {account.Name}.";
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostSetCashAsync(int accountId, decimal cash)
    {
        var account = await _db.Accounts.FirstOrDefaultAsync(a => a.Id == accountId && a.CustomerId == CustomerId);
        if (account != null && Portfolio.CanHoldInvestments(account.AccountType))
        {
            account.Cash = Math.Max(0, cash);
            await SyncAccountAsync(account);
            await _db.SaveChangesAsync();
            Message = $"Cash in {account.Name} set to {account.Cash:C}.";
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAddWatchAsync(string? symbol)
    {
        symbol = StockQuoteService.Normalize(symbol ?? "");
        if (!System.Text.RegularExpressions.Regex.IsMatch(symbol, @"^[A-Z0-9.\-]{1,12}$"))
        {
            WatchError = "Use the ticker symbol, e.g. AAPL or VTI.";
        }
        else if (await _db.WatchlistItems.AnyAsync(w => w.CustomerId == CustomerId && w.Symbol == symbol))
        {
            WatchError = $"{symbol} is already on your watchlist.";
        }
        else if (LivePrices && await _quotes.GetQuoteAsync(symbol) == null)
        {
            WatchError = $"Couldn't find a price for {symbol}. Free prices cover US stocks and ETFs.";
        }

        if (WatchError != null)
        {
            await LoadAsync(refreshPrices: false, forceRefresh: false);
            return Page();
        }

        _db.WatchlistItems.Add(new WatchlistItem { Symbol = symbol, CustomerId = CustomerId });
        await _db.SaveChangesAsync();
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRemoveWatchAsync(int id)
    {
        var item = await _db.WatchlistItems.FirstOrDefaultAsync(w => w.Id == id && w.CustomerId == CustomerId);
        if (item != null)
        {
            _db.WatchlistItems.Remove(item);
            await _db.SaveChangesAsync();
        }
        return RedirectToPage();
    }

    // A typed-in price has no "yesterday", so today's change is cleared.
    internal static void SetManualPrice(Holding h, decimal price)
    {
        h.LastPrice = price;
        h.PreviousClose = null;
        h.PriceUpdatedAt = DateTime.UtcNow;
    }

    private async Task SyncAccountAsync(Account account)
    {
        // Load the account's saved holdings into EF's change tracker, then read the tracker's
        // Local view: it also contains holdings added in this request but not saved yet,
        // and leaves out ones marked for deletion.
        await _db.Holdings.Where(h => h.AccountId == account.Id).LoadAsync();
        Portfolio.SyncBalance(account, _db.Holdings.Local.Where(h => h.AccountId == account.Id));
    }

    private async Task LoadAsync(bool refreshPrices, bool forceRefresh)
    {
        var accounts = await _db.Accounts
            .Where(a => a.CustomerId == CustomerId && Portfolio.InvestmentTypes.Contains(a.AccountType))
            .OrderBy(a => a.Name)
            .ToListAsync();
        var holdings = await _db.Holdings
            .Where(h => h.CustomerId == CustomerId)
            .OrderBy(h => h.Symbol)
            .ToListAsync();
        var watch = await _db.WatchlistItems
            .Where(w => w.CustomerId == CustomerId)
            .OrderBy(w => w.Symbol)
            .ToListAsync();

        var quotes = new Dictionary<string, StockQuote>();
        if (LivePrices && refreshPrices)
        {
            quotes = await _quotes.GetQuotesAsync(holdings.Select(h => h.Symbol).Concat(watch.Select(w => w.Symbol)), forceRefresh);
            foreach (var h in holdings)
            {
                if (quotes.TryGetValue(h.Symbol, out var q)) Portfolio.ApplyQuote(h, q);
            }
            // New prices change what the accounts are worth, so the balances used by net worth,
            // goals and the forecast are updated and saved too.
            foreach (var a in accounts) Portfolio.SyncBalance(a, holdings);
            await _db.SaveChangesAsync();
        }
        else if (LivePrices)
        {
            // Re-showing the page after a form error: use cached quotes only for the watchlist.
            quotes = await _quotes.GetQuotesAsync(watch.Select(w => w.Symbol));
        }

        Accounts = accounts.Select(a => new InvestmentAccountView(a, holdings.Where(h => h.AccountId == a.Id).ToList())).ToList();
        Watchlist = watch.Select(w => new WatchRow(w, quotes.GetValueOrDefault(w.Symbol))).ToList();
    }
}

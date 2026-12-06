using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Models;
using FinanceApp.Services;
using FinanceApp.Services.MarketData;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Investments;

// Fix the share count or average cost of a holding (e.g. after a sale or a typo),
// and set the price by hand when live prices are off.
public class EditModel : CustomerPageModel
{
    private readonly AppDbContext _db;
    private readonly StockQuoteService _quotes;
    public EditModel(AppDbContext db, StockQuoteService quotes)
    {
        _db = db;
        _quotes = quotes;
    }

    [BindProperty(SupportsGet = true)]
    public int Id { get; set; }

    public Holding? Holding { get; set; }
    public bool LivePrices => _quotes.LivePricesEnabled;

    [BindProperty, Required, Display(Name = "Shares"), Range(typeof(decimal), "0.000001", "1000000000", ErrorMessage = "Shares must be more than 0.")]
    public decimal? Quantity { get; set; }

    [BindProperty, Required, Display(Name = "Average cost per share"), Range(typeof(decimal), "0", "100000000", ErrorMessage = "Cost can't be negative.")]
    public decimal? AverageCost { get; set; }

    [BindProperty, Display(Name = "Current price"), Range(typeof(decimal), "0", "100000000", ErrorMessage = "Price can't be negative.")]
    public decimal? Price { get; set; }

    private Task<Holding?> FindAsync() => _db.Holdings.Include(h => h.Account)
        .FirstOrDefaultAsync(h => h.Id == Id && h.CustomerId == CustomerId);

    public async Task<IActionResult> OnGetAsync()
    {
        Holding = await FindAsync();
        if (Holding == null) return RedirectToPage("/Investments/Index");
        Quantity = Holding.Quantity;
        AverageCost = Holding.AverageCost;
        Price = Holding.LastPrice;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        Holding = await FindAsync();
        if (Holding == null) return RedirectToPage("/Investments/Index");
        if (!ModelState.IsValid) return Page();

        Holding.Quantity = Quantity!.Value;
        Holding.AverageCost = AverageCost!.Value;
        // With live prices on, the next quote would overwrite a typed price anyway, so only
        // a changed price is saved, and only when live prices are off.
        if (!LivePrices && Price is decimal p && p != Holding.LastPrice) IndexModel.SetManualPrice(Holding, p);

        var holdings = await _db.Holdings.Where(h => h.AccountId == Holding.AccountId).ToListAsync();
        Portfolio.SyncBalance(Holding.Account, holdings);
        await _db.SaveChangesAsync();

        TempData["Message"] = $"Saved {Holding.Symbol}.";
        return RedirectToPage("/Investments/Index");
    }
}

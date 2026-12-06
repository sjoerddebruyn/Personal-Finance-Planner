using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Models;
using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using System;

namespace FinanceApp.Pages.Forecast;

public record ForecastRow(string Account, decimal Start, decimal Change, decimal End);

public class IndexModel : PageModel
{
    private readonly AppDbContext _db;
    public IndexModel(AppDbContext db)
    {
        _db = db;
    }

    [BindProperty(SupportsGet = true)]
    public int CustomerId { get; set; }

    // null means all accounts
    [BindProperty]
    public int? AccountId { get; set; }

    [BindProperty, Range(1, 1000)]
    public int Duration { get; set; } = 1;

    [BindProperty]
    public TimeUnit Unit { get; set; } = TimeUnit.Months;

    public List<Account> Accounts { get; set; } = new();
    public List<ForecastRow> Results { get; set; } = new();

    public async Task<IActionResult> OnGetAsync()
    {
        if (CustomerId == 0) return RedirectToPage("/Index");

        await LoadAccountsAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostCalculateAsync()
    {
        if (CustomerId == 0) return RedirectToPage("/Index");

        await LoadAccountsAsync();
        if (!ModelState.IsValid) return Page();

        var selected = AccountId is null
            ? Accounts
            : Accounts.Where(a => a.Id == AccountId).ToList();

        var ids = selected.Select(a => a.Id).ToList();
        var statements = await _db.Statements
            .Where(s => ids.Contains(s.AccountId))
            .ToListAsync();

        decimal months = Forecasting.ToMonths(Duration, Unit);
        double years = Forecasting.ToYears(Duration, Unit);

        foreach (var a in selected)
        {
            var change = Forecasting.NetChange(a, statements.Where(s => s.AccountId == a.Id), months);
            // issue with rate is it does not take into account when rate is paid and applied
            // clean up this statement
            Results.Add(new ForecastRow(a.AccountType, a.Balance, change, ((a.Balance + change)*(decimal)Math.Pow((double)((a.Rate/100) + 1), years))));
        }

        return Page();
    }

    private async Task LoadAccountsAsync()
    {
        Accounts = await _db.Accounts
            .Where(a => a.CustomerId == CustomerId)
            .ToListAsync();
    }
}
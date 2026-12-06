using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Models;
using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Forecast;

public record ChartSeries(string Name, IReadOnlyList<decimal> Values);

public class IndexModel : PageModel
{
    private const int MaxYears = 50;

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
    public int Duration { get; set; } = 12;

    [BindProperty]
    public TimeUnit Unit { get; set; } = TimeUnit.Months;

    [BindProperty, Display(Name = "Group by")]
    public ForecastPeriod Period { get; set; } = ForecastPeriod.Monthly;

    public List<Account> Accounts { get; set; } = new();
    public List<TimelinePeriod> Timeline { get; set; } = new();
    public DateOnly StartDate { get; set; }

    // Chart data: x labels are the period end dates, first series is net worth when there is more than one account.
    public List<string> ChartLabels { get; set; } = new();
    public List<ChartSeries> ChartSeries { get; set; } = new();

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

        StartDate = DateOnly.FromDateTime(DateTime.Today);
        var end = Forecasting.EndDate(StartDate, Math.Max(Duration, 1), Unit);
        if (end > StartDate.AddYears(MaxYears))
        {
            ModelState.AddModelError(nameof(Duration), $"Forecasts can run at most {MaxYears} years.");
        }
        if (!ModelState.IsValid) return Page();

        var selected = AccountId is null
            ? Accounts
            : Accounts.Where(a => a.Id == AccountId).ToList();

        var ids = selected.Select(a => a.Id).ToList();
        var statements = await _db.Statements
            .Where(s => ids.Contains(s.AccountId))
            .ToListAsync();

        Timeline = Forecasting.BuildTimeline(selected, statements, StartDate, end, Period);
        BuildChart(selected);

        return Page();
    }

    private void BuildChart(List<Account> selected)
    {
        if (Timeline.Count == 0) return;

        // Start the chart at today's balances so the first point is where you are now.
        ChartLabels.Add(StartDate.ToString("d MMM yyyy"));
        ChartLabels.AddRange(Timeline.Select(p => p.End.ToString("d MMM yyyy")));

        if (selected.Count > 1)
        {
            var start = selected.Sum(a => Forecasting.IsLiability(a) ? -a.Balance : a.Balance);
            ChartSeries.Add(new ChartSeries("Net worth", Timeline.Select(p => p.NetWorth).Prepend(start).ToList()));
        }

        foreach (var a in selected)
        {
            var values = Timeline.Select(p => p.Accounts.First(r => r.AccountId == a.Id).Closing).Prepend(a.Balance).ToList();
            var name = Forecasting.DisplayName(a) + (Forecasting.IsLiability(a) ? " (owed)" : "");
            ChartSeries.Add(new ChartSeries(name, values));
        }
    }

    private async Task LoadAccountsAsync()
    {
        Accounts = await _db.Accounts
            .Where(a => a.CustomerId == CustomerId)
            .ToListAsync();
    }
}

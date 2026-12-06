using FinanceApp.Data;
using FinanceApp.Models;
using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Dashboard;

public record TypeTotal(string Type, decimal Total, bool Liability);

public class IndexModel : PageModel
{
    private readonly AppDbContext _db;
    public IndexModel(AppDbContext db)
    {
        _db = db;
    }

    [BindProperty(SupportsGet = true)]
    public int CustomerId { get; set; }

    public Customer? Customer { get; set; }
    public List<Account> Accounts { get; set; } = new();
    public List<Goal> Goals { get; set; } = new();
    public List<Statement> Statements { get; set; } = new();

    public decimal NetWorthTotal => NetWorth.Total(Accounts);
    public decimal Assets => NetWorth.TotalAssets(Accounts);
    public decimal Liabilities => NetWorth.TotalLiabilities(Accounts);

    // Recurring income minus recurring expenses, per month.
    public decimal MonthlyIncome => Statements.Select(NetWorth.MonthlyAmount).Where(m => m > 0).Sum();
    public decimal MonthlyExpenses => -Statements.Select(NetWorth.MonthlyAmount).Where(m => m < 0).Sum();
    public decimal MonthlyNet => MonthlyIncome - MonthlyExpenses;

    public decimal GoalTarget => Goals.Sum(g => g.GoalVal);
    public decimal GoalSaved => Goals.Sum(g => g.Balance);
    // Assets not yet set aside for any goal.
    public decimal Unallocated => Assets - GoalSaved;

    public List<TypeTotal> ByType => Accounts
        .GroupBy(a => a.AccountType)
        .Select(g => new TypeTotal(g.Key, g.Sum(a => a.Balance), NetWorth.IsLiability(g.Key)))
        .OrderBy(t => t.Liability)
        .ThenByDescending(t => t.Total)
        .ToList();

    public static int Percent(decimal part, decimal whole) =>
        whole <= 0 ? 0 : (int)Math.Clamp(Math.Round(part / whole * 100), 0, 100);

    public async Task<IActionResult> OnGetAsync()
    {
        if (CustomerId == 0) return RedirectToPage("/Customers/Index");

        Customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == CustomerId);
        if (Customer == null) return RedirectToPage("/Customers/Index");

        Accounts = await _db.Accounts.Where(a => a.CustomerId == CustomerId).ToListAsync();
        Goals = await _db.Goals.Include(g => g.Account).Where(g => g.CustomerId == CustomerId).ToListAsync();
        Statements = await _db.Statements.Where(s => s.CustomerId == CustomerId).ToListAsync();
        return Page();
    }
}

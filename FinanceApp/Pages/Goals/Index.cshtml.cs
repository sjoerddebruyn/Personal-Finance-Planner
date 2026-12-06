using FinanceApp.Data;
using FinanceApp.Models;
using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Goals;

public class IndexModel : PageModel
{
    private readonly AppDbContext _db;
    public IndexModel(AppDbContext db){
        _db = db;
    }

    [BindProperty(SupportsGet = true)]
    public int CustomerId { get; set; }

    [BindProperty]
    public GoalInput Input { get; set; } = new();

    [BindProperty]
    public decimal? Paycheck { get; set; }

    [TempData]
    public string? Message { get; set; }

    public Customer? Customer { get; set; }
    public List<Account> Accounts { get; set; } = new();
    public List<Goal> Goals { get; set; } = new();

    public IEnumerable<Account> GoalAccounts => Accounts.Where(GoalAllocation.CanHoldGoals);
    public decimal Allocated(Account a) => GoalAllocation.Allocated(a.Id, Goals);
    public decimal Available(Account a) => GoalAllocation.Available(a, Goals);
    public decimal TotalPercent => Goals.Sum(g => g.ContributionPercent);
    public SelectList AccountOptions => GoalInput.AccountOptions(Accounts, Goals);

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await LoadAsync()) return RedirectToPage("/Customers/Index");
        return Page();
    }

    public async Task<IActionResult> OnPostAddAsync()
    {
        if (!await LoadAsync()) return RedirectToPage("/Customers/Index");

        ModelState.Remove(nameof(Paycheck));
        Input.Validate(ModelState, nameof(Input), Accounts, Goals);
        if (!ModelState.IsValid) return Page();

        var goal = new Goal { CustomerId = CustomerId };
        Input.ApplyTo(goal);
        _db.Goals.Add(goal);
        await _db.SaveChangesAsync();

        Message = $"Added goal \"{goal.Name}\".";
        return RedirectToPage(new { customerId = CustomerId });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int goalId)
    {
        var goal = await _db.Goals.FirstOrDefaultAsync(g => g.Id == goalId && g.CustomerId == CustomerId);
        if (goal != null)
        {
            _db.Goals.Remove(goal);
            await _db.SaveChangesAsync();
            Message = $"Deleted goal \"{goal.Name}\". Its {goal.Balance:C} is free again.";
        }
        return RedirectToPage(new { customerId = CustomerId });
    }

    public async Task<IActionResult> OnPostSplitAsync()
    {
        if (!await LoadAsync()) return RedirectToPage("/Customers/Index");

        ModelState.Clear();
        if (Paycheck is not > 0)
        {
            ModelState.AddModelError(nameof(Paycheck), "Enter the paycheck amount.");
            return Page();
        }
        if (!Goals.Any(g => g.ContributionPercent > 0 && g.AccountId != null))
        {
            ModelState.AddModelError(nameof(Paycheck), "Give at least one goal a % of each paycheck first.");
            return Page();
        }

        var result = GoalAllocation.SplitPaycheck(Paycheck.Value, Goals, Accounts);
        await _db.SaveChangesAsync();

        var parts = result.Shares.Select(s => s.Added < s.Requested
            ? $"{s.Goal.Name} +{s.Added:C} (of {s.Requested:C}: {(s.Goal.Balance >= s.Goal.GoalVal ? "goal reached" : "not enough free in the account")})"
            : $"{s.Goal.Name} +{s.Added:C}");
        Message = $"Split {Paycheck.Value:C}: {string.Join("; ", parts)}. Not assigned to a goal: {result.Unassigned:C}.";
        return RedirectToPage(new { customerId = CustomerId });
    }

    // Loads the customer with their accounts and goals. Goals are tracked so a paycheck split can save them.
    private async Task<bool> LoadAsync()
    {
        if (CustomerId == 0) return false;
        Customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == CustomerId);
        if (Customer == null) return false;

        Accounts = await _db.Accounts.Where(a => a.CustomerId == CustomerId).ToListAsync();
        Goals = await _db.Goals.Where(g => g.CustomerId == CustomerId).OrderBy(g => g.Id).ToListAsync();
        return true;
    }
}

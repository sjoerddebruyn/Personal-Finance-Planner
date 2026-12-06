using FinanceApp.Data;
using FinanceApp.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Goals;

public class EditModel : PageModel
{
    private readonly AppDbContext _db;
    public EditModel(AppDbContext db)
    {
        _db = db;
    }

    [BindProperty(SupportsGet = true)]
    public int CustomerId { get; set; }

    [BindProperty(SupportsGet = true)]
    public int GoalId { get; set; }

    [BindProperty]
    public GoalInput Input { get; set; } = new();

    public Goal Goal { get; set; } = null!;
    public List<Account> Accounts { get; set; } = new();
    public List<Goal> Goals { get; set; } = new();

    public SelectList AccountOptions => GoalInput.AccountOptions(Accounts, Goals, GoalId);

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await LoadAsync()) return RedirectToPage("Index", new { customerId = CustomerId });
        Input = GoalInput.From(Goal);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!await LoadAsync()) return RedirectToPage("Index", new { customerId = CustomerId });

        Input.Validate(ModelState, nameof(Input), Accounts, Goals, GoalId);
        if (!ModelState.IsValid) return Page();

        Input.ApplyTo(Goal);
        await _db.SaveChangesAsync();

        TempData["Message"] = $"Saved goal \"{Goal.Name}\".";
        return RedirectToPage("Index", new { customerId = CustomerId });
    }

    // Loads the goal only if it belongs to this customer, plus the customer's accounts and goals.
    private async Task<bool> LoadAsync()
    {
        if (CustomerId == 0 || GoalId == 0) return false;
        var goal = await _db.Goals.FirstOrDefaultAsync(g => g.Id == GoalId && g.CustomerId == CustomerId);
        if (goal == null) return false;
        Goal = goal;

        Accounts = await _db.Accounts.Where(a => a.CustomerId == CustomerId).ToListAsync();
        Goals = await _db.Goals.Where(g => g.CustomerId == CustomerId).ToListAsync();
        return true;
    }
}

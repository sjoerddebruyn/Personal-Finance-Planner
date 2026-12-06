using System.ComponentModel.DataAnnotations;
using System.Globalization;
using FinanceApp.Data;
using FinanceApp.Models;
using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Budgets;

// One editable row of the budgets table. A list of these is posted back when you press Save,
// because the inputs are named Rows[0].Name, Rows[0].MonthlyBudget, Rows[1].Name, ...
// and ASP.NET Core's model binder turns those names back into a List<BudgetRow>.
public class BudgetRow
{
    public int Id { get; set; }

    [Required, StringLength(50)]
    public string Name { get; set; } = "";

    [Range(0, 1_000_000_000, ErrorMessage = "A budget can't be negative.")]
    public decimal? MonthlyBudget { get; set; }
}

public class IndexModel : CustomerPageModel
{
    private readonly AppDbContext _db;
    public IndexModel(AppDbContext db) => _db = db;

    // Which month to show, as "2026-12". Empty means the current month.
    [BindProperty(SupportsGet = true)]
    public string? Month { get; set; }

    [BindProperty]
    public List<BudgetRow> Rows { get; set; } = new();

    [BindProperty, StringLength(50), Display(Name = "Category name")]
    public string? NewName { get; set; }

    [BindProperty, Range(0, 1_000_000_000, ErrorMessage = "A budget can't be negative."), Display(Name = "Monthly budget")]
    public decimal? NewBudget { get; set; }

    [TempData]
    public string? Message { get; set; }

    public DateOnly SelectedMonth { get; private set; }
    public List<Category> Categories { get; private set; } = new();
    public List<Statement> Expenses { get; private set; } = new();

    public string MonthLabel => SelectedMonth.ToString("MMMM yyyy", CultureInfo.CurrentCulture);
    public string PrevMonth => SelectedMonth.AddMonths(-1).ToString("yyyy-MM");
    public string NextMonth => SelectedMonth.AddMonths(1).ToString("yyyy-MM");

    public decimal SpentIn(int? categoryId) =>
        Expenses.Where(s => s.CategoryId == categoryId).Sum(s => Services.BudgetRules.SpentInMonth(s, SelectedMonth));
    public decimal UncategorizedSpent => SpentIn(null);
    public decimal TotalBudget => Categories.Sum(c => c.MonthlyBudget ?? 0);
    public decimal TotalSpent => Expenses.Sum(s => Services.BudgetRules.SpentInMonth(s, SelectedMonth));

    public async Task OnGetAsync()
    {
        await LoadAsync();
        // Copy the saved values into the editable rows.
        Rows = Categories.Select(c => new BudgetRow { Id = c.Id, Name = c.Name, MonthlyBudget = c.MonthlyBudget }).ToList();
    }

    // Saves every name and budget in the table in one go.
    public async Task<IActionResult> OnPostSaveAsync()
    {
        ModelState.Remove(nameof(NewName));
        ModelState.Remove(nameof(NewBudget));

        await LoadAsync();
        var duplicate = Rows.GroupBy(r => r.Name.Trim(), StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null) ModelState.AddModelError("", $"You have two categories called \"{duplicate.Key}\".");
        if (!ModelState.IsValid) return Page();

        foreach (var row in Rows)
        {
            // Look the category up in the customer's own list, so a forged id can't edit someone else's.
            var category = Categories.FirstOrDefault(c => c.Id == row.Id);
            if (category == null) continue;
            category.Name = row.Name.Trim();
            category.MonthlyBudget = row.MonthlyBudget;
        }
        await _db.SaveChangesAsync();
        Message = "Budgets saved.";
        return RedirectToPage(new { Month });
    }

    public async Task<IActionResult> OnPostAddAsync()
    {
        // Only the add form's fields matter for this button; ignore the table.
        foreach (var key in ModelState.Keys.Where(k => k.StartsWith(nameof(Rows))).ToList()) ModelState.Remove(key);

        await LoadAsync();
        var name = NewName?.Trim() ?? "";
        if (name.Length == 0) ModelState.AddModelError(nameof(NewName), "Enter a name.");
        else if (Categories.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
            ModelState.AddModelError(nameof(NewName), "You already have a category with that name.");
        if (!ModelState.IsValid)
        {
            Rows = Categories.Select(c => new BudgetRow { Id = c.Id, Name = c.Name, MonthlyBudget = c.MonthlyBudget }).ToList();
            return Page();
        }

        _db.Categories.Add(new Category { Name = name, MonthlyBudget = NewBudget, CustomerId = CustomerId });
        await _db.SaveChangesAsync();
        Message = $"Added {name}.";
        return RedirectToPage(new { Month });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var category = await _db.Categories.FirstOrDefaultAsync(c => c.Id == id && c.CustomerId == CustomerId);
        if (category != null)
        {
            // The database's "set null" rule (see AppDbContext) un-files the category's statements.
            _db.Categories.Remove(category);
            await _db.SaveChangesAsync();
            Message = $"Deleted {category.Name}. Its statements are now uncategorized.";
        }
        return RedirectToPage(new { Month });
    }

    public async Task<IActionResult> OnPostDefaultsAsync()
    {
        await Services.BudgetRules.AddDefaultsAsync(_db, CustomerId);
        Message = "Added the starter categories. Set a monthly budget for the ones you want to keep an eye on.";
        return RedirectToPage(new { Month });
    }

    private async Task LoadAsync()
    {
        SelectedMonth = DateOnly.TryParseExact(Month, "yyyy-MM", out var m) ? m : DateOnly.FromDateTime(DateTime.Today);
        SelectedMonth = new DateOnly(SelectedMonth.Year, SelectedMonth.Month, 1);

        Categories = await _db.Categories
            .Where(c => c.CustomerId == CustomerId)
            .OrderBy(c => c.Name)
            .ToListAsync();
        var incomeType = nameof(StatementKind.Income);
        Expenses = await _db.Statements
            .Where(s => s.CustomerId == CustomerId && s.StatementType != incomeType)
            .ToListAsync();
    }
}

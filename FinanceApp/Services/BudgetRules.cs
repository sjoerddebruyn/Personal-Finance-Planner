using FinanceApp.Data;
using FinanceApp.Models;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Services;

/// <summary>Spending in one category during one month, compared with its budget.</summary>
/// <param name="CategoryId">null for the "Uncategorized" row.</param>
/// <param name="Budget">The monthly limit, or null when none is set.</param>
public record CategorySpending(int? CategoryId, string Name, decimal Spent, decimal? Budget)
{
    public decimal? Remaining => Budget - Spent;
    public bool OverBudget => Budget is { } b && Spent > b;
    // How full the budget is, 0-100 (capped so a progress bar never overflows).
    public int PercentUsed => Budget is { } b && b > 0 ? (int)Math.Min(100, Math.Round(Spent / b * 100)) : 0;
}

// Rules for categories and monthly budgets, used by the Budgets, Statements and Dashboard pages.
// Kept here (not in a page) so the math can be unit tested without a web server or database.
public static class BudgetRules
{
    public const string UncategorizedName = "Uncategorized";

    // The starter list every new customer gets. They can rename or delete any of them.
    public static readonly string[] DefaultNames =
    {
        "Housing", "Groceries", "Utilities", "Transport", "Dining out", "Health",
        "Insurance", "Subscriptions", "Entertainment", "Shopping", "Other"
    };

    /// <summary>
    /// Adds the default categories for a customer who has none yet. Existing expenses whose
    /// statement type clearly matches a category (Rent, Subscription) are filed under it.
    /// </summary>
    public static async Task AddDefaultsAsync(AppDbContext db, int customerId)
    {
        if (await db.Categories.AnyAsync(c => c.CustomerId == customerId)) return;

        var categories = DefaultNames.Select(n => new Category { Name = n, CustomerId = customerId }).ToList();
        db.Categories.AddRange(categories);

        var byKind = new Dictionary<string, Category>
        {
            [nameof(StatementKind.Rent)] = categories.First(c => c.Name == "Housing"),
            [nameof(StatementKind.Subscription)] = categories.First(c => c.Name == "Subscriptions"),
        };
        var uncategorized = await db.Statements
            .Where(s => s.CustomerId == customerId && s.CategoryId == null)
            .ToListAsync();
        foreach (var s in uncategorized)
        {
            // Setting the navigation property (not the id) lets EF fill in the new category's id on save.
            if (byKind.TryGetValue(s.StatementType, out var category)) s.Category = category;
        }

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// How much each expense statement costs during the calendar month containing <paramref name="month"/>.
    /// Dated statements count the payments that really fall in that month (so a weekly bill counts 4 or 5
    /// times). A recurring statement with no first pay date counts its monthly average instead, and a
    /// one-time statement with no date is left out because we can't tell which month it belongs to.
    /// </summary>
    public static decimal SpentInMonth(Statement s, DateOnly month)
    {
        if (Forecasting.IsIncome(s)) return 0;

        var first = new DateOnly(month.Year, month.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);

        if (s.StartDate == null)
        {
            if (s.OneTime || !Enum.TryParse<StatementFrequency>(s.Frequency, out var frequency)) return 0;
            return Forecasting.ToMonthly(s.Balance, frequency);
        }

        // Occurrences counts dates after its start argument, so start the day before the 1st.
        return Forecasting.Occurrences(s, first.AddDays(-1), last).Count() * s.Balance;
    }

    /// <summary>
    /// One row per category with what was spent in the month, plus an "Uncategorized" row when any
    /// expense has no category. Categories with neither spending nor a budget are left out.
    /// </summary>
    public static List<CategorySpending> SpendingByCategory(
        IEnumerable<Statement> statements, IEnumerable<Category> categories, DateOnly month)
    {
        var spentByCategory = statements
            .GroupBy(s => s.CategoryId)
            .ToDictionary(g => g.Key ?? 0, g => g.Sum(s => SpentInMonth(s, month)));

        var rows = categories
            .Select(c => new CategorySpending(c.Id, c.Name, spentByCategory.GetValueOrDefault(c.Id), c.MonthlyBudget))
            .Where(r => r.Spent > 0 || r.Budget != null)
            .OrderByDescending(r => r.Spent)
            .ThenBy(r => r.Name)
            .ToList();

        // Statements with no category, or one that belongs to someone else's list, land here.
        var known = categories.Select(c => c.Id).ToHashSet();
        decimal uncategorized = spentByCategory.Where(kv => !known.Contains(kv.Key)).Sum(kv => kv.Value);
        if (uncategorized > 0) rows.Add(new CategorySpending(null, UncategorizedName, uncategorized, null));

        return rows;
    }
}

using FinanceApp.Models;
using FinanceApp.Services;

namespace FinanceApp.Tests;

public class BudgetRulesTests
{
    private static readonly DateOnly December = new(2026, 12, 1);

    private static Statement Expense(decimal amount, StatementFrequency? frequency, DateTime? startDate, int? categoryId = null) =>
        new()
        {
            StatementType = nameof(StatementKind.Bill), Name = "x", Description = "", Balance = amount,
            OneTime = frequency == null, Frequency = frequency?.ToString() ?? "Once",
            StartDate = startDate, CategoryId = categoryId
        };

    [Fact]
    public void Monthly_expense_counts_once()
    {
        Assert.Equal(1200m, BudgetRules.SpentInMonth(Expense(1200m, StatementFrequency.Monthly, new DateTime(2026, 1, 1)), December));
    }

    [Fact]
    public void Weekly_expense_counts_every_payment_in_the_month()
    {
        // Tuesdays in December 2026: 1, 8, 15, 22, 29 -> five payments.
        Assert.Equal(250m, BudgetRules.SpentInMonth(Expense(50m, StatementFrequency.Weekly, new DateTime(2026, 11, 24)), December));
    }

    [Fact]
    public void Payment_on_the_first_of_the_month_is_included()
    {
        Assert.Equal(80m, BudgetRules.SpentInMonth(Expense(80m, StatementFrequency.Monthly, new DateTime(2026, 12, 1)), December));
    }

    [Fact]
    public void Yearly_expense_only_counts_in_its_month()
    {
        var insurance = Expense(600m, StatementFrequency.Yearly, new DateTime(2026, 3, 15));
        Assert.Equal(0m, BudgetRules.SpentInMonth(insurance, December));
        Assert.Equal(600m, BudgetRules.SpentInMonth(insurance, new DateOnly(2027, 3, 1)));
    }

    [Fact]
    public void Recurring_without_date_uses_monthly_average()
    {
        Assert.Equal(50m, BudgetRules.SpentInMonth(Expense(600m, StatementFrequency.Yearly, null), December));
    }

    [Fact]
    public void One_time_counts_only_in_its_month_and_undated_is_skipped()
    {
        Assert.Equal(300m, BudgetRules.SpentInMonth(Expense(300m, null, new DateTime(2026, 12, 24)), December));
        Assert.Equal(0m, BudgetRules.SpentInMonth(Expense(300m, null, new DateTime(2026, 11, 24)), December));
        Assert.Equal(0m, BudgetRules.SpentInMonth(Expense(300m, null, null), December));
    }

    [Fact]
    public void Income_is_not_spending()
    {
        var pay = Expense(3000m, StatementFrequency.Monthly, new DateTime(2026, 1, 1));
        pay.StatementType = nameof(StatementKind.Income);
        Assert.Equal(0m, BudgetRules.SpentInMonth(pay, December));
    }

    [Fact]
    public void SpendingByCategory_groups_compares_and_adds_uncategorized()
    {
        var categories = new List<Category>
        {
            new() { Id = 1, Name = "Housing", MonthlyBudget = 1000m },
            new() { Id = 2, Name = "Groceries", MonthlyBudget = 400m },
            new() { Id = 3, Name = "Pets" },                       // no budget, no spending -> hidden
            new() { Id = 4, Name = "Travel", MonthlyBudget = 200m } // budget, no spending -> shown
        };
        var statements = new List<Statement>
        {
            Expense(1200m, StatementFrequency.Monthly, new DateTime(2026, 1, 3), categoryId: 1),
            Expense(100m, StatementFrequency.Weekly, new DateTime(2026, 11, 24), categoryId: 2), // 5 x 100
            Expense(30m, StatementFrequency.Monthly, new DateTime(2026, 1, 9)),                  // uncategorized
        };

        var rows = BudgetRules.SpendingByCategory(statements, categories, December);

        Assert.Equal(new[] { "Housing", "Groceries", "Travel", "Uncategorized" }, rows.Select(r => r.Name));
        var housing = rows[0];
        Assert.True(housing.OverBudget);
        Assert.Equal(-200m, housing.Remaining);
        Assert.Equal(100, housing.PercentUsed);
        Assert.Equal(500m, rows[1].Spent);
        Assert.Equal(0m, rows[2].Spent);
        Assert.False(rows[2].OverBudget);
        Assert.Null(rows[3].CategoryId);
        Assert.Equal(30m, rows[3].Spent);
    }
}

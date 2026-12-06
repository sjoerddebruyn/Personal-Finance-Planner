using FinanceApp.Models;
using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FinanceApp.Pages.Statements;

/// <summary>
/// Friendly wording for statements, shared by the Statements list and Edit pages.
/// The database keeps the short enum names ("BiWeekly"); people see the labels below ("Every 2 weeks").
/// </summary>
public static class StatementText
{
    public static string FrequencyLabel(string? frequency) => frequency switch
    {
        nameof(StatementFrequency.Weekly) => "Every week",
        nameof(StatementFrequency.BiWeekly) => "Every 2 weeks",
        nameof(StatementFrequency.Monthly) => "Every month",
        nameof(StatementFrequency.Quarterly) => "Every 3 months",
        nameof(StatementFrequency.Yearly) => "Every year",
        "Once" => "Once",
        _ => frequency ?? ""
    };

    /// <summary>
    /// The type dropdown, split into two groups so it is obvious which types add money and which take it away.
    /// SelectListItem.Group makes the tag helper render an &lt;optgroup&gt; heading for each group.
    /// </summary>
    public static List<SelectListItem> TypeOptions(string? selected)
    {
        var moneyIn = new SelectListGroup { Name = "Money in" };
        var moneyOut = new SelectListGroup { Name = "Money out" };
        return Enum.GetNames<StatementKind>()
            .Select(name => new SelectListItem
            {
                Value = name,
                Text = name,
                Group = name == nameof(StatementKind.Income) ? moneyIn : moneyOut,
                Selected = name == selected
            })
            .ToList();
    }

    public static List<SelectListItem> FrequencyOptions(string? selected) =>
        Enum.GetNames<StatementFrequency>()
            .Select(name => new SelectListItem(FrequencyLabel(name), name, name == selected))
            .ToList();

    /// <summary>What the statement adds to or takes from the account in an average month (0 for one-time ones).</summary>
    public static decimal PerMonth(Statement s) => Math.Abs(NetWorth.MonthlyAmount(s));
}

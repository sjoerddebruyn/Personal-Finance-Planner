using System.ComponentModel.DataAnnotations;
using FinanceApp.Models;
using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FinanceApp.Pages.Goals;

// Form fields shared by the add form (Index) and the Edit page.
public class GoalInput
{
    [Required]
    public string Name { get; set; } = "";

    public string? Description { get; set; }

    [Display(Name = "Target amount")]
    [Range(0.01, 1_000_000_000, ErrorMessage = "The target must be more than 0.")]
    public decimal GoalVal { get; set; }

    [Display(Name = "Amount set aside")]
    [Range(0, 1_000_000_000, ErrorMessage = "The amount set aside cannot be negative.")]
    public decimal Balance { get; set; }

    [Display(Name = "Account")]
    [Required(ErrorMessage = "Select the account that holds the money for this goal.")]
    public int? AccountId { get; set; }

    [Display(Name = "% of each paycheck")]
    [Range(0, 100, ErrorMessage = "Enter a percentage between 0 and 100.")]
    public decimal ContributionPercent { get; set; }

    public static GoalInput From(Goal g) => new()
    {
        Name = g.Name,
        Description = g.Description,
        GoalVal = g.GoalVal,
        Balance = g.Balance,
        AccountId = g.AccountId,
        ContributionPercent = g.ContributionPercent
    };

    public void ApplyTo(Goal g)
    {
        g.Name = Name.Trim();
        g.Description = Description?.Trim() ?? "";
        g.GoalVal = GoalVal;
        g.Balance = Balance;
        g.AccountId = AccountId;
        g.ContributionPercent = ContributionPercent;
    }

    // Business rules: the account must be the customer's own asset account, the goals on an
    // account may not set aside more than its balance (no overdraft), and paycheck percentages
    // across all of the customer's goals may not exceed 100%.
    // `goals` are all of the customer's goals; `editingId` is the goal being changed, if any.
    public void Validate(ModelStateDictionary modelState, string prefix,
        List<Account> accounts, List<Goal> goals, int? editingId = null)
    {
        var account = accounts.FirstOrDefault(a => a.Id == AccountId);
        if (AccountId != null && account == null)
        {
            modelState.AddModelError($"{prefix}.{nameof(AccountId)}", "That account was not found.");
        }
        else if (account != null && !GoalAllocation.CanHoldGoals(account))
        {
            modelState.AddModelError($"{prefix}.{nameof(AccountId)}",
                $"{account.AccountType} accounts cannot hold goals. Pick a checking, savings, investment or retirement account.");
        }
        else if (account != null)
        {
            var available = GoalAllocation.Available(account, goals, editingId);
            if (Balance > available)
            {
                modelState.AddModelError($"{prefix}.{nameof(Balance)}",
                    $"{account.Name} only has {available:C} that is not already set aside for other goals.");
            }
        }

        var otherPercent = goals.Where(g => g.Id != editingId).Sum(g => g.ContributionPercent);
        if (otherPercent + ContributionPercent > 100)
        {
            modelState.AddModelError($"{prefix}.{nameof(ContributionPercent)}",
                $"Your other goals already take {otherPercent:0.##}% of each paycheck, so this goal can take at most {100 - otherPercent:0.##}%.");
        }
    }

    public static SelectList AccountOptions(List<Account> accounts, List<Goal> goals, int? editingId = null) =>
        new(accounts.Where(GoalAllocation.CanHoldGoals).Select(a => new
        {
            a.Id,
            Label = $"{(string.IsNullOrWhiteSpace(a.Name) ? a.AccountType : a.Name)} ({a.AccountType}), {GoalAllocation.Available(a, goals, editingId):C} free"
        }), "Id", "Label");
}

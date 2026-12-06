using FinanceApp.Models;

namespace FinanceApp.Services;

// Rules for setting money aside in goals. Goals do not move money: they earmark part of an
// account's balance, so the goals linked to an account may never add up to more than its balance.
public static class GoalAllocation
{
    // Account types whose balance is money the customer owns and can set aside.
    public static readonly string[] AssetTypes = { "Checking", "Savings", "Investment", "Retirement" };

    public static bool CanHoldGoals(Account account) => AssetTypes.Contains(account.AccountType);

    // Amount of the account already set aside, optionally ignoring one goal (the one being edited).
    public static decimal Allocated(int accountId, IEnumerable<Goal> goals, int? excludeGoalId = null) =>
        goals.Where(g => g.AccountId == accountId && g.Id != excludeGoalId).Sum(g => g.Balance);

    // Amount of the account that is still free to set aside.
    public static decimal Available(Account account, IEnumerable<Goal> goals, int? excludeGoalId = null) =>
        Math.Max(0, account.Balance - Allocated(account.Id, goals, excludeGoalId));

    public record Share(Goal Goal, decimal Requested, decimal Added);

    public record SplitResult(List<Share> Shares, decimal Unassigned);

    // Divides a paycheck over the goals by their contribution percent. Each goal gets at most what it
    // still needs to reach its target and what its account still has free; the rest stays unassigned.
    // Updates the goals' balances in place.
    public static SplitResult SplitPaycheck(decimal amount, List<Goal> goals, List<Account> accounts)
    {
        var free = accounts.ToDictionary(a => a.Id, a => Available(a, goals));
        var shares = new List<Share>();

        foreach (var goal in goals.Where(g => g.ContributionPercent > 0 && g.AccountId != null).OrderBy(g => g.Id))
        {
            var requested = Math.Round(amount * goal.ContributionPercent / 100m, 2);
            var stillNeeded = Math.Max(0, goal.GoalVal - goal.Balance);
            var accountFree = free.GetValueOrDefault(goal.AccountId!.Value);
            var added = Math.Min(requested, Math.Min(stillNeeded, accountFree));

            goal.Balance += added;
            free[goal.AccountId.Value] = accountFree - added;
            shares.Add(new Share(goal, requested, added));
        }

        return new SplitResult(shares, amount - shares.Sum(s => s.Added));
    }
}

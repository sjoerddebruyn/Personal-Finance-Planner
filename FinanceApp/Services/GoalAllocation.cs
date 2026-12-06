using FinanceApp.Models;

namespace FinanceApp.Services;

// Rules for setting money aside in goals. A goal earmarks part of an account's balance, so the goals
// linked to an account may never add up to more than its balance. Money only moves between accounts
// when a new paycheck is split: then each goal's share is sent to the goal's account.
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

    // Moved: the part of the paycheck that went from the deposit account to goals in other accounts.
    public record SplitResult(List<Share> Shares, decimal Unassigned, decimal Moved = 0);

    // Divides a paycheck over the goals by their contribution percent, in goal order. Updates goals and accounts in place.
    //
    // depositInto == null: the paycheck is already counted in your balances, so nothing is added to any account.
    //   Each goal gets at most what it still needs and what its account still has free.
    // depositInto == an account: the paycheck is new money paid into that account. Each goal gets at most what it
    //   still needs; a goal in another account has its share moved there, so the money ends up where the goal is.
    //   Whatever no goal takes stays in the deposit account.
    public static SplitResult SplitPaycheck(decimal amount, List<Goal> goals, List<Account> accounts, Account? depositInto = null)
    {
        if (depositInto != null) depositInto.Balance += amount;

        var free = accounts.ToDictionary(a => a.Id, a => Available(a, goals));
        var shares = new List<Share>();
        decimal moved = 0;

        foreach (var goal in goals.Where(g => g.ContributionPercent > 0 && g.AccountId != null).OrderBy(g => g.Id))
        {
            var requested = Math.Round(amount * goal.ContributionPercent / 100m, 2);
            var stillNeeded = Math.Max(0, goal.GoalVal - goal.Balance);
            var accountFree = free.GetValueOrDefault(goal.AccountId!.Value);
            var added = depositInto == null
                ? Math.Min(requested, Math.Min(stillNeeded, accountFree))
                : Math.Min(requested, stillNeeded);

            goal.Balance += added;
            if (depositInto != null && goal.AccountId != depositInto.Id
                && accounts.FirstOrDefault(a => a.Id == goal.AccountId) is { } goalAccount)
            {
                depositInto.Balance -= added;
                goalAccount.Balance += added;
                moved += added;
            }
            else
            {
                free[goal.AccountId.Value] = accountFree - added;
            }
            shares.Add(new Share(goal, requested, added));
        }

        return new SplitResult(shares, amount - shares.Sum(s => s.Added), moved);
    }
}

using FinanceApp.Models;

namespace FinanceApp.Services;

/// <summary>How the forecast timeline is grouped into rows.</summary>
public enum ForecastPeriod { Weekly, Monthly }

/// <summary>One account's movement within one period of the timeline.</summary>
/// <param name="Income">Income paid into the account during the period (user perspective, positive).</param>
/// <param name="Expenses">Expenses paid from the account during the period (user perspective, positive).</param>
/// <param name="Interest">Interest posted during the period, in account-balance terms (for a loan or credit card it increases what is owed).</param>
/// <param name="GoalTransfers">Paycheck shares moved between accounts for goals (user perspective): positive when money
/// arrived here for a goal, negative when a paycheck paid here sent part of itself to a goal in another account.</param>
public record AccountPeriod(
    int AccountId,
    string Account,
    bool IsLiability,
    decimal Opening,
    decimal Income,
    decimal Expenses,
    decimal Interest,
    decimal Closing,
    decimal GoalTransfers = 0)
{
    /// <summary>Contribution to net worth: liabilities count against it.</summary>
    public decimal NetWorthClosing => IsLiability ? -Closing : Closing;
}

/// <summary>One row of the timeline: a period (inclusive dates) and every account in it.</summary>
public record TimelinePeriod(DateOnly Start, DateOnly End, IReadOnlyList<AccountPeriod> Accounts)
{
    public decimal Income => Accounts.Sum(a => a.Income);
    public decimal Expenses => Accounts.Sum(a => a.Expenses);
    public decimal NetWorth => Accounts.Sum(a => a.NetWorthClosing);
}

/// <summary>Where a goal ends up over the forecast.</summary>
/// <param name="ReachedOn">The day the goal hits its target: the forecast start if it already has, null if not within the forecast.</param>
public record GoalProjection(
    int GoalId,
    string Name,
    int? AccountId,
    decimal Target,
    decimal StartBalance,
    decimal EndBalance,
    decimal ContributionPercent,
    DateOnly? ReachedOn)
{
    public bool AlreadyReached => Target > 0 && StartBalance >= Target;
    /// <summary>Share of the target saved by the end of the forecast, 0 to 1.</summary>
    public decimal Progress => Target <= 0 ? 1 : Math.Min(1, EndBalance / Target);
}

/// <summary>Everything the forecast works out: the timeline and each goal's projection.</summary>
public record ForecastResult(List<TimelinePeriod> Timeline, List<GoalProjection> Goals);

public static class Forecasting
{
    private const decimal DaysPerMonth = 30.4375m;
    private const decimal DaysPerYear = 365.25m;

    public static decimal ToMonths(int duration, TimeUnit unit) => unit switch
    {
        TimeUnit.Days => duration / DaysPerMonth,
        TimeUnit.Weeks => duration * 7 / DaysPerMonth,
        TimeUnit.Months => duration,
        TimeUnit.Years => duration * 12m,
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };

    public static decimal ToYears(int duration, TimeUnit unit) => unit switch
    {
        TimeUnit.Days => duration / DaysPerYear,
        TimeUnit.Weeks => duration * 7 / DaysPerYear,
        TimeUnit.Months => duration / 12m,
        TimeUnit.Years => duration,
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };

    public static decimal ToMonthly(decimal amount, StatementFrequency frequency) => frequency switch
    {
        StatementFrequency.Weekly => amount * 52 / 12,
        StatementFrequency.BiWeekly => amount * 26 / 12,
        StatementFrequency.Monthly => amount,
        StatementFrequency.Quarterly => amount / 3,
        StatementFrequency.Yearly => amount / 12,
        _ => throw new ArgumentOutOfRangeException(nameof(frequency))
    };

    /// <summary>The last day of a forecast that starts on <paramref name="start"/> and runs for the given duration.</summary>
    public static DateOnly EndDate(DateOnly start, int duration, TimeUnit unit) => unit switch
    {
        TimeUnit.Days => start.AddDays(duration),
        TimeUnit.Weeks => start.AddDays(duration * 7),
        TimeUnit.Months => start.AddMonths(duration),
        TimeUnit.Years => start.AddYears(duration),
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };

    public static bool IsLiability(Account account) => account.AccountType is "Credit" or "Loan";

    public static bool IsIncome(Statement statement) => statement.StatementType == nameof(StatementKind.Income);

    /// <summary>
    /// Every date a statement pays out after <paramref name="start"/> up to and including <paramref name="end"/>.
    /// Recurring statements repeat from their StartDate; one with no StartDate is anchored on the forecast
    /// start, so its first payment falls one interval later. A one-time statement with no date pays on the
    /// first day of the forecast. Anything dated on the start day itself is treated as already in the balance.
    /// </summary>
    public static IEnumerable<DateOnly> Occurrences(Statement statement, DateOnly start, DateOnly end)
    {
        if (statement.OneTime)
        {
            var date = statement.StartDate is { } d ? DateOnly.FromDateTime(d) : start.AddDays(1);
            if (date > start && date <= end) yield return date;
            yield break;
        }

        if (!Enum.TryParse<StatementFrequency>(statement.Frequency, out var frequency)) yield break;

        var anchor = statement.StartDate is { } a ? DateOnly.FromDateTime(a) : start;

        // Step from the anchor by whole intervals. Months are always added to the anchor itself,
        // so a payment on the 31st lands on the last day of shorter months and returns to the 31st.
        for (int k = 0; ; k++)
        {
            var date = frequency switch
            {
                StatementFrequency.Weekly => anchor.AddDays(7 * k),
                StatementFrequency.BiWeekly => anchor.AddDays(14 * k),
                StatementFrequency.Monthly => anchor.AddMonths(k),
                StatementFrequency.Quarterly => anchor.AddMonths(3 * k),
                StatementFrequency.Yearly => anchor.AddYears(k),
                _ => throw new ArgumentOutOfRangeException(nameof(statement))
            };
            if (date > end) yield break;
            if (date > start) yield return date;
        }
    }

    /// <summary>
    /// The timeline only, without goals. See <see cref="Simulate"/> for how it is worked out.
    /// </summary>
    public static List<TimelinePeriod> BuildTimeline(
        IEnumerable<Account> accounts,
        IEnumerable<Statement> statements,
        DateOnly start,
        DateOnly end,
        ForecastPeriod period = ForecastPeriod.Monthly)
        => Simulate(accounts, statements, Array.Empty<Goal>(), start, end, period).Timeline;

    /// <summary>
    /// Simulates every account day by day from the end of <paramref name="start"/> through <paramref name="end"/>.
    /// <list type="bullet">
    /// <item>Statements post on their pay dates: income adds to its account, expenses take from it.</item>
    /// <item>Every income payment is treated as a paycheck. Each goal with a ContributionPercent takes its share
    /// (rounded to cents, never more than the goal still needs), in goal order, the same way the Goals page splits a
    /// paycheck. If the goal lives in another account, that share is moved there, so the money really shows up in the
    /// goal's account. The day a goal's balance reaches its target is its projected date.</item>
    /// <item>Interest accrues daily on the closing balance at Rate% a year (Rate / 365 per day) and is posted, so it
    /// compounds, at the end of each calendar month and on the final day.</item>
    /// </list>
    /// The result is grouped into weekly or calendar-month periods. Nothing passed in is changed.
    /// </summary>
    public static ForecastResult Simulate(
        IEnumerable<Account> accounts,
        IEnumerable<Statement> statements,
        IEnumerable<Goal> goals,
        DateOnly start,
        DateOnly end,
        ForecastPeriod period = ForecastPeriod.Monthly)
    {
        var accountList = accounts.ToList();
        var accountIds = accountList.Select(a => a.Id).ToHashSet();
        var goalList = goals.OrderBy(g => g.Id).ToList();
        var timeline = new List<TimelinePeriod>();

        // A goal can only receive paycheck shares when it is linked to an account in this forecast.
        var goalBalance = goalList.ToDictionary(g => g.Id, g => g.Balance);
        var reachedOn = goalList.ToDictionary(g => g.Id, g => g.Balance >= g.GoalVal ? start : (DateOnly?)null);
        var contributing = goalList
            .Where(g => g.ContributionPercent > 0 && g.AccountId is { } id && accountIds.Contains(id))
            .ToList();

        if (end <= start || accountList.Count == 0)
            return new ForecastResult(timeline, Project(goalList, goalBalance, reachedOn));

        // Pre-compute every payment by date, so each simulated day is a quick lookup.
        var paymentsByDate = new Dictionary<DateOnly, List<Statement>>();
        foreach (var s in statements.Where(s => accountIds.Contains(s.AccountId)))
        {
            foreach (var date in Occurrences(s, start, end))
            {
                if (!paymentsByDate.TryGetValue(date, out var list)) paymentsByDate[date] = list = new();
                list.Add(s);
            }
        }

        var liability = accountList.ToDictionary(a => a.Id, IsLiability);
        var balance = accountList.ToDictionary(a => a.Id, a => a.Balance);
        var accrued = accountList.ToDictionary(a => a.Id, _ => 0m);

        // Adds money to an account from the user's point of view. For credit and loans the balance is what you owe,
        // so money coming in lowers it.
        void Credit(int accountId, decimal amount) => balance[accountId] += liability[accountId] ? -amount : amount;

        var periodStart = start.AddDays(1);
        while (periodStart <= end)
        {
            var periodEnd = period == ForecastPeriod.Weekly
                ? periodStart.AddDays(6)
                : new DateOnly(periodStart.Year, periodStart.Month, DateTime.DaysInMonth(periodStart.Year, periodStart.Month));
            if (periodEnd > end) periodEnd = end;

            // Running totals for this period, per account.
            var opening = new Dictionary<int, decimal>(balance);
            var income = accountList.ToDictionary(a => a.Id, _ => 0m);
            var expenses = accountList.ToDictionary(a => a.Id, _ => 0m);
            var interest = accountList.ToDictionary(a => a.Id, _ => 0m);
            var goalTransfers = accountList.ToDictionary(a => a.Id, _ => 0m);

            for (var day = periodStart; day <= periodEnd; day = day.AddDays(1))
            {
                // 1. Payments of the day, then each paycheck's goal shares.
                if (paymentsByDate.TryGetValue(day, out var todays))
                {
                    foreach (var s in todays)
                    {
                        if (!IsIncome(s))
                        {
                            expenses[s.AccountId] += s.Balance;
                            Credit(s.AccountId, -s.Balance);
                            continue;
                        }

                        income[s.AccountId] += s.Balance;
                        Credit(s.AccountId, s.Balance);

                        foreach (var goal in contributing)
                        {
                            var requested = Math.Round(s.Balance * goal.ContributionPercent / 100m, 2);
                            var added = Math.Min(requested, Math.Max(0, goal.GoalVal - goalBalance[goal.Id]));
                            if (added <= 0) continue;

                            goalBalance[goal.Id] += added;
                            var target = goal.AccountId!.Value;
                            if (target != s.AccountId)
                            {
                                Credit(s.AccountId, -added);
                                Credit(target, added);
                                goalTransfers[s.AccountId] -= added;
                                goalTransfers[target] += added;
                            }
                            if (reachedOn[goal.Id] is null && goalBalance[goal.Id] >= goal.GoalVal) reachedOn[goal.Id] = day;
                        }
                    }
                }

                // 2. Interest on what is in each account at the end of the day.
                bool monthEnd = day.AddDays(1).Day == 1;
                foreach (var account in accountList)
                {
                    accrued[account.Id] += balance[account.Id] * (account.Rate / 100m / 365m);
                    if (monthEnd || day == end)
                    {
                        decimal posted = Math.Round(accrued[account.Id], 2, MidpointRounding.AwayFromZero);
                        balance[account.Id] += posted;
                        interest[account.Id] += posted;
                        accrued[account.Id] = 0;
                    }
                }
            }

            var rows = accountList.Select(a => new AccountPeriod(a.Id, DisplayName(a), liability[a.Id],
                opening[a.Id], income[a.Id], expenses[a.Id], interest[a.Id], balance[a.Id], goalTransfers[a.Id])).ToList();
            timeline.Add(new TimelinePeriod(periodStart, periodEnd, rows));
            periodStart = periodEnd.AddDays(1);
        }

        return new ForecastResult(timeline, Project(goalList, goalBalance, reachedOn));
    }

    private static List<GoalProjection> Project(List<Goal> goals, Dictionary<int, decimal> endBalance, Dictionary<int, DateOnly?> reachedOn) =>
        goals.Select(g => new GoalProjection(g.Id, g.Name, g.AccountId, g.GoalVal, g.Balance, endBalance[g.Id],
            g.ContributionPercent, reachedOn[g.Id])).ToList();

    public static string DisplayName(Account account) =>
        string.IsNullOrWhiteSpace(account.Name) ? account.AccountType : $"{account.Name} ({account.AccountType})";
}

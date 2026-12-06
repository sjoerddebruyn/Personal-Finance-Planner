using FinanceApp.Models;

namespace FinanceApp.Services;

/// <summary>How the forecast timeline is grouped into rows.</summary>
public enum ForecastPeriod { Weekly, Monthly }

/// <summary>One account's movement within one period of the timeline.</summary>
/// <param name="Income">Income paid into the account during the period (user perspective, positive).</param>
/// <param name="Expenses">Expenses paid from the account during the period (user perspective, positive).</param>
/// <param name="Interest">Interest posted during the period, in account-balance terms (for a loan or credit card it increases what is owed).</param>
public record AccountPeriod(
    int AccountId,
    string Account,
    bool IsLiability,
    decimal Opening,
    decimal Income,
    decimal Expenses,
    decimal Interest,
    decimal Closing)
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
    /// Simulates every account day by day from the end of <paramref name="start"/> through <paramref name="end"/>.
    /// Statements post on their pay dates. Interest accrues daily on the closing balance at Rate% a year
    /// (Rate / 365 per day) and is posted, so it compounds, at the end of each calendar month and on the
    /// final day. The result is grouped into weekly or calendar-month periods.
    /// </summary>
    public static List<TimelinePeriod> BuildTimeline(
        IEnumerable<Account> accounts,
        IEnumerable<Statement> statements,
        DateOnly start,
        DateOnly end,
        ForecastPeriod period = ForecastPeriod.Monthly)
    {
        var accountList = accounts.ToList();
        var timeline = new List<TimelinePeriod>();
        if (end <= start || accountList.Count == 0) return timeline;

        // Pre-compute each account's payments by date.
        var payments = new Dictionary<int, Dictionary<DateOnly, (decimal Income, decimal Expenses)>>();
        foreach (var account in accountList)
        {
            var byDate = new Dictionary<DateOnly, (decimal Income, decimal Expenses)>();
            foreach (var s in statements.Where(s => s.AccountId == account.Id))
            {
                foreach (var date in Occurrences(s, start, end))
                {
                    byDate.TryGetValue(date, out var t);
                    byDate[date] = IsIncome(s) ? (t.Income + s.Balance, t.Expenses) : (t.Income, t.Expenses + s.Balance);
                }
            }
            payments[account.Id] = byDate;
        }

        var balance = accountList.ToDictionary(a => a.Id, a => a.Balance);
        var accrued = accountList.ToDictionary(a => a.Id, _ => 0m);

        var periodStart = start.AddDays(1);
        while (periodStart <= end)
        {
            var periodEnd = period == ForecastPeriod.Weekly
                ? periodStart.AddDays(6)
                : new DateOnly(periodStart.Year, periodStart.Month, DateTime.DaysInMonth(periodStart.Year, periodStart.Month));
            if (periodEnd > end) periodEnd = end;

            var rows = new List<AccountPeriod>(accountList.Count);
            foreach (var account in accountList)
            {
                bool liability = IsLiability(account);
                decimal dailyRate = account.Rate / 100m / 365m;
                decimal opening = balance[account.Id];
                decimal income = 0, expenses = 0, interest = 0;

                for (var day = periodStart; day <= periodEnd; day = day.AddDays(1))
                {
                    if (payments[account.Id].TryGetValue(day, out var p))
                    {
                        income += p.Income;
                        expenses += p.Expenses;
                        // For credit and loans the balance is what you owe, so the direction flips.
                        decimal net = p.Income - p.Expenses;
                        balance[account.Id] += liability ? -net : net;
                    }

                    accrued[account.Id] += balance[account.Id] * dailyRate;

                    bool monthEnd = day.AddDays(1).Day == 1;
                    if (monthEnd || day == end)
                    {
                        decimal posted = Math.Round(accrued[account.Id], 2, MidpointRounding.AwayFromZero);
                        balance[account.Id] += posted;
                        interest += posted;
                        accrued[account.Id] = 0;
                    }
                }

                rows.Add(new AccountPeriod(account.Id, DisplayName(account), liability,
                    opening, income, expenses, interest, balance[account.Id]));
            }

            timeline.Add(new TimelinePeriod(periodStart, periodEnd, rows));
            periodStart = periodEnd.AddDays(1);
        }

        return timeline;
    }

    public static string DisplayName(Account account) =>
        string.IsNullOrWhiteSpace(account.Name) ? account.AccountType : $"{account.Name} ({account.AccountType})";
}

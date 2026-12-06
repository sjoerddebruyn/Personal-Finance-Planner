using FinanceApp.Models;

namespace FinanceApp.Services;

public static class Forecasting
{
    private const decimal DaysPerMonth = 30.4375m;

    public static decimal ToMonths(int duration, TimeUnit unit) => unit switch
    {
        TimeUnit.Days => duration / DaysPerMonth,
        TimeUnit.Weeks => duration * 7 / DaysPerMonth,
        TimeUnit.Months => duration,
        TimeUnit.Years => duration * 12m,
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };

    public static double ToYears(int duration, TimeUnit unit) => unit switch
    {
        TimeUnit.Days => duration / 365,
        TimeUnit.Weeks => duration / 52,
        TimeUnit.Months => duration / 12,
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

    // Net change to the account over the given number of months.
    public static decimal NetChange(Account account, IEnumerable<Statement> statements, decimal months)
    {
        decimal change = 0;

        foreach (var s in statements)
        {
            // Income adds, everything else subtracts
            decimal signed = s.StatementType == nameof(StatementKind.Income) ? s.Balance : -s.Balance;

            if (s.OneTime)
            {
                change += signed;
            }
            else if (Enum.TryParse<StatementFrequency>(s.Frequency, out var frequency))
            {
                change += ToMonthly(signed, frequency) * months;
            }
        }

        // For credit and loans the balance is what you owe, so the direction flips
        bool liability = account.AccountType is "Credit" or "Loan";
        return liability ? -change : change;
    }
}
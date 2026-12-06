using FinanceApp.Models;

namespace FinanceApp.Services;

// Shared net-worth math, used by the Accounts, Goals and Dashboard pages.
public static class NetWorth
{
    public static readonly string[] AssetTypes = { "Checking", "Savings", "Investment", "Retirement" };
    public static readonly string[] LiabilityTypes = { "Credit", "Loan" };

    public static bool IsLiability(string accountType) => LiabilityTypes.Contains(accountType);

    public static decimal TotalFor(IEnumerable<Account> accounts, string type) =>
        accounts.Where(a => a.AccountType == type).Sum(a => a.Balance);

    public static decimal TotalAssets(IEnumerable<Account> accounts) =>
        accounts.Where(a => AssetTypes.Contains(a.AccountType)).Sum(a => a.Balance);

    // Credit and loan balances are what you owe.
    public static decimal TotalLiabilities(IEnumerable<Account> accounts) =>
        accounts.Where(a => LiabilityTypes.Contains(a.AccountType)).Sum(a => a.Balance);

    public static decimal Total(IEnumerable<Account> accounts) =>
        TotalAssets(accounts) - TotalLiabilities(accounts);

    // Statement amount converted to a monthly figure; income positive, everything else negative.
    // One-time statements are left out because they are not part of the monthly rhythm.
    public static decimal MonthlyAmount(Statement s)
    {
        if (s.OneTime || !Enum.TryParse<StatementFrequency>(s.Frequency, out var frequency)) return 0;
        decimal signed = s.StatementType == nameof(StatementKind.Income) ? s.Balance : -s.Balance;
        return Forecasting.ToMonthly(signed, frequency);
    }
}

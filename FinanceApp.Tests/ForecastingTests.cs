using FinanceApp.Models;
using FinanceApp.Services;

namespace FinanceApp.Tests;

public class ForecastingTests
{
    private static readonly DateOnly Start = new(2027, 1, 1);

    private static Account Checking(decimal balance = 1000m, decimal rate = 0m, int id = 1) =>
        new() { Id = id, AccountType = "Checking", Name = "Main", Balance = balance, Rate = rate };

    private static Statement Recurring(string type, decimal amount, StatementFrequency frequency, DateTime? startDate, int accountId = 1) =>
        new() { StatementType = type, Name = type, Description = "", Balance = amount, OneTime = false, Frequency = frequency.ToString(), StartDate = startDate, AccountId = accountId };

    private static Statement Once(string type, decimal amount, DateTime? date, int accountId = 1) =>
        new() { StatementType = type, Name = type, Description = "", Balance = amount, OneTime = true, Frequency = "Once", StartDate = date, AccountId = accountId };

    // ---- unit conversions ----

    [Theory]
    [InlineData(6, TimeUnit.Months, 0.5)]
    [InlineData(18, TimeUnit.Months, 1.5)]
    [InlineData(26, TimeUnit.Weeks, 0.4983)]
    [InlineData(100, TimeUnit.Days, 0.2738)]
    [InlineData(3, TimeUnit.Years, 3)]
    public void ToYears_keeps_fractions_of_a_year(int duration, TimeUnit unit, double expected)
    {
        Assert.Equal((decimal)expected, Math.Round(Forecasting.ToYears(duration, unit), 4));
    }

    [Theory]
    [InlineData(StatementFrequency.Weekly, 52)]
    [InlineData(StatementFrequency.BiWeekly, 26)]
    [InlineData(StatementFrequency.Monthly, 12)]
    [InlineData(StatementFrequency.Quarterly, 4)]
    [InlineData(StatementFrequency.Yearly, 1)]
    public void ToMonthly_annualises_correctly(StatementFrequency frequency, int perYear)
    {
        Assert.Equal(100m * perYear, Math.Round(Forecasting.ToMonthly(100m, frequency) * 12, 6));
    }

    [Theory]
    [InlineData(10, TimeUnit.Days, "2027-01-11")]
    [InlineData(2, TimeUnit.Weeks, "2027-01-15")]
    [InlineData(3, TimeUnit.Months, "2027-04-01")]
    [InlineData(1, TimeUnit.Years, "2028-01-01")]
    public void EndDate_adds_the_duration(int duration, TimeUnit unit, string expected)
    {
        Assert.Equal(DateOnly.Parse(expected), Forecasting.EndDate(Start, duration, unit));
    }

    // ---- pay dates ----

    [Fact]
    public void Biweekly_pay_lands_on_real_dates()
    {
        var pay = Recurring("Income", 1500m, StatementFrequency.BiWeekly, new DateTime(2026, 12, 25));
        var dates = Forecasting.Occurrences(pay, Start, new DateOnly(2027, 2, 28)).ToList();
        Assert.Equal(new[] { new DateOnly(2027, 1, 8), new DateOnly(2027, 1, 22), new DateOnly(2027, 2, 5), new DateOnly(2027, 2, 19) }, dates);
    }

    [Fact]
    public void Monthly_on_the_31st_clamps_to_month_end_and_returns()
    {
        var rent = Recurring("Rent", 900m, StatementFrequency.Monthly, new DateTime(2027, 1, 31));
        var dates = Forecasting.Occurrences(rent, Start, new DateOnly(2027, 4, 30)).ToList();
        Assert.Equal(new[] { new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 31), new DateOnly(2027, 4, 30) }, dates);
    }

    [Fact]
    public void Payment_on_the_start_day_is_already_in_the_balance()
    {
        var pay = Recurring("Income", 100m, StatementFrequency.Weekly, new DateTime(2027, 1, 1));
        var dates = Forecasting.Occurrences(pay, Start, new DateOnly(2027, 1, 15)).ToList();
        Assert.Equal(new[] { new DateOnly(2027, 1, 8), new DateOnly(2027, 1, 15) }, dates);
    }

    [Fact]
    public void Future_start_date_has_no_payments_before_it()
    {
        var bill = Recurring("Bill", 50m, StatementFrequency.Monthly, new DateTime(2027, 3, 10));
        var dates = Forecasting.Occurrences(bill, Start, new DateOnly(2027, 4, 30)).ToList();
        Assert.Equal(new[] { new DateOnly(2027, 3, 10), new DateOnly(2027, 4, 10) }, dates);
    }

    [Fact]
    public void Statement_without_a_date_is_anchored_on_the_forecast_start()
    {
        var sub = Recurring("Subscription", 10m, StatementFrequency.Monthly, null);
        var dates = Forecasting.Occurrences(sub, Start, new DateOnly(2027, 3, 1)).ToList();
        Assert.Equal(new[] { new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 1) }, dates);
    }

    [Fact]
    public void One_time_statement_only_counts_inside_the_window()
    {
        var end = new DateOnly(2027, 1, 31);
        Assert.Single(Forecasting.Occurrences(Once("Other", 200m, new DateTime(2027, 1, 20)), Start, end));
        Assert.Empty(Forecasting.Occurrences(Once("Other", 200m, new DateTime(2027, 2, 20)), Start, end));
        Assert.Empty(Forecasting.Occurrences(Once("Other", 200m, new DateTime(2026, 12, 20)), Start, end));
    }

    // ---- timeline ----

    [Fact]
    public void Weekly_rows_only_include_payments_that_fall_in_that_week()
    {
        // Biweekly rent should only show up in the weeks it is actually paid.
        var rent = Recurring("Rent", 400m, StatementFrequency.BiWeekly, new DateTime(2027, 1, 5));
        var timeline = Forecasting.BuildTimeline(new[] { Checking() }, new[] { rent }, Start, new DateOnly(2027, 1, 29), ForecastPeriod.Weekly);

        Assert.Equal(4, timeline.Count);
        Assert.Equal(new[] { 400m, 0m, 400m, 0m }, timeline.Select(p => p.Accounts[0].Expenses));
        Assert.Equal(200m, timeline[^1].Accounts[0].Closing);
    }

    [Fact]
    public void Monthly_rows_follow_calendar_months_and_clip_at_the_ends()
    {
        var timeline = Forecasting.BuildTimeline(new[] { Checking() }, Array.Empty<Statement>(),
            new DateOnly(2027, 1, 15), new DateOnly(2027, 3, 10));

        Assert.Equal(new[] { (new DateOnly(2027, 1, 16), new DateOnly(2027, 1, 31)),
                             (new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28)),
                             (new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 10)) },
            timeline.Select(p => (p.Start, p.End)));
    }

    [Fact]
    public void Balances_chain_from_one_period_to_the_next()
    {
        var pay = Recurring("Income", 2000m, StatementFrequency.Monthly, new DateTime(2027, 1, 25));
        var rent = Recurring("Rent", 1200m, StatementFrequency.Monthly, new DateTime(2027, 1, 1));
        var timeline = Forecasting.BuildTimeline(new[] { Checking(rate: 2m) }, new[] { pay, rent }, Start, Forecasting.EndDate(Start, 6, TimeUnit.Months));

        for (int i = 1; i < timeline.Count; i++)
            Assert.Equal(timeline[i - 1].Accounts[0].Closing, timeline[i].Accounts[0].Opening);
        foreach (var p in timeline)
        {
            var r = p.Accounts[0];
            Assert.Equal(r.Closing, r.Opening + r.Income - r.Expenses + r.Interest);
        }
    }

    [Fact]
    public void Interest_compounds_monthly()
    {
        // 12% a year on $10,000 with nothing else: daily accrual posted at each month end.
        var savings = Checking(balance: 10_000m, rate: 12m);
        var timeline = Forecasting.BuildTimeline(new[] { savings }, Array.Empty<Statement>(), new DateOnly(2026, 12, 31), new DateOnly(2027, 12, 31));

        Assert.Equal(12, timeline.Count);
        // First month: 31 days of simple daily interest.
        Assert.Equal(Math.Round(10_000m * 0.12m / 365m * 31m, 2), timeline[0].Accounts[0].Interest);
        // Later months earn more than the first because interest is earned on interest.
        Assert.True(timeline[2].Accounts[0].Interest > timeline[0].Accounts[0].Interest * 28m / 31m);
        // Over a year the result beats simple interest ($1,200) and is close to monthly compounding.
        var closing = timeline[^1].Accounts[0].Closing;
        Assert.InRange(closing, 11_250m, 11_300m);
    }

    [Fact]
    public void Interest_for_a_partial_year_is_not_dropped()
    {
        // The old ToYears returned 0 for anything under a year, so six months earned nothing.
        var savings = Checking(balance: 10_000m, rate: 5m);
        var timeline = Forecasting.BuildTimeline(new[] { savings }, Array.Empty<Statement>(), Start, Forecasting.EndDate(Start, 6, TimeUnit.Months));

        Assert.InRange(timeline.Sum(p => p.Accounts[0].Interest), 245m, 255m);
    }

    [Fact]
    public void Interest_uses_the_balance_after_each_pay_date()
    {
        var deposit = Once("Income", 10_000m, new DateTime(2027, 1, 16));
        var timeline = Forecasting.BuildTimeline(new[] { Checking(balance: 0m, rate: 3.65m) }, new[] { deposit }, Start, new DateOnly(2027, 1, 31));

        // $10,000 at 0.01% a day for 16 days (16th through 31st).
        Assert.Equal(16m, timeline[0].Accounts[0].Interest);
    }

    [Fact]
    public void Loans_shrink_with_payments_and_grow_with_interest()
    {
        var loan = new Account { Id = 2, AccountType = "Loan", Name = "Car", Balance = 5000m, Rate = 6m };
        var payment = Recurring("Income", 500m, StatementFrequency.Monthly, new DateTime(2027, 1, 15), accountId: 2);
        var timeline = Forecasting.BuildTimeline(new[] { loan }, new[] { payment }, Start, new DateOnly(2027, 1, 31));

        var row = timeline[0].Accounts[0];
        Assert.True(row.IsLiability);
        Assert.True(row.Interest > 0);
        Assert.Equal(5000m - 500m + row.Interest, row.Closing);
        Assert.Equal(-row.Closing, timeline[0].NetWorth);
    }

    [Fact]
    public void Net_worth_subtracts_liabilities_and_statements_stay_on_their_account()
    {
        var accounts = new[] { Checking(balance: 3000m), new Account { Id = 2, AccountType = "Credit", Name = "Card", Balance = 1000m } };
        var statements = new[]
        {
            Recurring("Income", 1000m, StatementFrequency.Monthly, new DateTime(2027, 1, 10), accountId: 1),
            Recurring("Bill", 200m, StatementFrequency.Monthly, new DateTime(2027, 1, 20), accountId: 2),
        };
        var timeline = Forecasting.BuildTimeline(accounts, statements, Start, new DateOnly(2027, 1, 31));

        Assert.Equal(4000m, timeline[0].Accounts[0].Closing);
        Assert.Equal(1200m, timeline[0].Accounts[1].Closing);
        Assert.Equal(2800m, timeline[0].NetWorth);
    }

    [Fact]
    public void Empty_or_backwards_range_gives_an_empty_timeline()
    {
        Assert.Empty(Forecasting.BuildTimeline(new[] { Checking() }, Array.Empty<Statement>(), Start, Start));
        Assert.Empty(Forecasting.BuildTimeline(Array.Empty<Account>(), Array.Empty<Statement>(), Start, Start.AddMonths(1)));
    }
}

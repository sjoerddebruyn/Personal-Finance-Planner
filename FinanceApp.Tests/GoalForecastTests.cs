using FinanceApp.Models;
using FinanceApp.Services;

namespace FinanceApp.Tests;

// Goals inside the forecast, and the Goals page paycheck split.
public class GoalForecastTests
{
    private static readonly DateOnly Start = new(2027, 1, 1);

    private static Account Acct(int id, string type, decimal balance = 0m) =>
        new() { Id = id, AccountType = type, Name = type, Balance = balance };

    private static Goal GoalIn(int id, int? accountId, decimal target, decimal saved = 0m, decimal percent = 0m) =>
        new() { Id = id, Name = $"Goal {id}", GoalVal = target, Balance = saved, ContributionPercent = percent, AccountId = accountId };

    private static Statement Pay(decimal amount, DateTime first, int accountId = 1, StatementFrequency frequency = StatementFrequency.Monthly) =>
        new() { StatementType = "Income", Name = "Pay", Description = "", Balance = amount, Frequency = frequency.ToString(), StartDate = first, AccountId = accountId };

    // ---- forecast ----

    [Fact]
    public void Goal_reaches_its_target_on_the_paycheck_that_fills_it()
    {
        // $2,000 a month on the 15th, 10% to a $500 goal: $200, $400, then $100 on 15 March fills it.
        var accounts = new[] { Acct(1, "Checking", 1000m) };
        var goal = GoalIn(1, 1, 500m, percent: 10m);
        var result = Forecasting.Simulate(accounts, new[] { Pay(2000m, new DateTime(2027, 1, 15)) }, new[] { goal }, Start, new DateOnly(2027, 6, 30));

        var g = Assert.Single(result.Goals);
        Assert.Equal(new DateOnly(2027, 3, 15), g.ReachedOn);
        Assert.Equal(500m, g.EndBalance);
        Assert.Equal(0m, goal.Balance); // the real goal is not changed by a forecast
    }

    [Fact]
    public void Goal_share_moves_from_the_paycheck_account_to_the_goal_account()
    {
        var accounts = new[] { Acct(1, "Checking", 0m), Acct(2, "Savings", 0m) };
        var goal = GoalIn(1, 2, 10_000m, percent: 25m);
        var result = Forecasting.Simulate(accounts, new[] { Pay(2000m, new DateTime(2027, 1, 15)) }, new[] { goal }, Start, new DateOnly(2027, 1, 31));

        var checking = result.Timeline[0].Accounts[0];
        var savings = result.Timeline[0].Accounts[1];
        Assert.Equal(1500m, checking.Closing);
        Assert.Equal(-500m, checking.GoalTransfers);
        Assert.Equal(500m, savings.Closing);
        Assert.Equal(500m, savings.GoalTransfers);
        Assert.Equal(2000m, result.Timeline[0].NetWorth); // moving money does not change net worth
        // The row still adds up: opening + income - expenses + interest + goal moves = closing.
        foreach (var r in result.Timeline[0].Accounts)
            Assert.Equal(r.Closing, r.Opening + r.Income - r.Expenses + r.Interest + r.GoalTransfers);
    }

    [Fact]
    public void Goal_stops_taking_money_once_reached_and_the_rest_stays()
    {
        var accounts = new[] { Acct(1, "Checking"), Acct(2, "Savings") };
        var goal = GoalIn(1, 2, 300m, saved: 100m, percent: 50m);
        var result = Forecasting.Simulate(accounts, new[] { Pay(1000m, new DateTime(2027, 1, 10)) }, new[] { goal }, Start, new DateOnly(2027, 3, 31));

        // Only $200 was still needed, so only $200 moves in total.
        Assert.Equal(200m, result.Timeline.Last().Accounts[1].Closing);
        Assert.Equal(2800m, result.Timeline.Last().Accounts[0].Closing);
        Assert.Equal(new DateOnly(2027, 1, 10), result.Goals[0].ReachedOn);
    }

    [Fact]
    public void Several_goals_each_take_their_percent_in_goal_order()
    {
        var accounts = new[] { Acct(1, "Checking"), Acct(2, "Savings") };
        var goals = new[] { GoalIn(2, 2, 1000m, percent: 20m), GoalIn(1, 1, 1000m, percent: 10m) };
        var result = Forecasting.Simulate(accounts, new[] { Pay(1000m, new DateTime(2027, 1, 5)) }, goals, Start, new DateOnly(2027, 1, 31));

        Assert.Equal(100m, result.Goals.Single(g => g.GoalId == 1).EndBalance);
        Assert.Equal(200m, result.Goals.Single(g => g.GoalId == 2).EndBalance);
        Assert.Equal(800m, result.Timeline[0].Accounts[0].Closing); // goal 1 stays in checking, earmarked
    }

    [Fact]
    public void Goal_without_percent_or_account_gets_no_date_and_reached_goals_count_from_the_start()
    {
        var accounts = new[] { Acct(1, "Checking", 5000m) };
        var goals = new[] { GoalIn(1, 1, 500m), GoalIn(2, null, 500m, percent: 10m), GoalIn(3, 1, 500m, saved: 500m) };
        var result = Forecasting.Simulate(accounts, new[] { Pay(2000m, new DateTime(2027, 1, 15)) }, goals, Start, new DateOnly(2027, 12, 31));

        Assert.Null(result.Goals[0].ReachedOn);
        Assert.Null(result.Goals[1].ReachedOn);
        Assert.Equal(0m, result.Goals[1].EndBalance);
        Assert.True(result.Goals[2].AlreadyReached);
        Assert.Equal(Start, result.Goals[2].ReachedOn);
    }

    [Fact]
    public void Expenses_are_not_paychecks()
    {
        var accounts = new[] { Acct(1, "Checking", 1000m) };
        var rent = new Statement { StatementType = "Rent", Name = "Rent", Description = "", Balance = 500m, Frequency = "Monthly", StartDate = new DateTime(2027, 1, 3), AccountId = 1 };
        var result = Forecasting.Simulate(accounts, new[] { rent }, new[] { GoalIn(1, 1, 500m, percent: 50m) }, Start, new DateOnly(2027, 1, 31));

        Assert.Equal(0m, result.Goals[0].EndBalance);
    }

    // ---- Goals page paycheck split ----

    [Fact]
    public void Split_into_an_account_adds_the_paycheck_and_moves_goal_shares()
    {
        var checking = Acct(1, "Checking", 100m);
        var savings = Acct(2, "Savings", 0m);
        var goals = new List<Goal> { GoalIn(1, 2, 1000m, percent: 30m), GoalIn(2, 1, 1000m, percent: 10m) };

        var result = GoalAllocation.SplitPaycheck(1000m, goals, new List<Account> { checking, savings }, depositInto: checking);

        Assert.Equal(300m, savings.Balance);
        Assert.Equal(800m, checking.Balance); // 100 + 1000 - 300 moved
        Assert.Equal(300m, goals[0].Balance);
        Assert.Equal(100m, goals[1].Balance); // stays in checking, earmarked
        Assert.Equal(300m, result.Moved);
        Assert.Equal(600m, result.Unassigned);
    }

    [Fact]
    public void Split_already_in_balance_only_earmarks_free_money()
    {
        var savings = Acct(2, "Savings", 150m);
        var goals = new List<Goal> { GoalIn(1, 2, 1000m, percent: 50m) };

        var result = GoalAllocation.SplitPaycheck(1000m, goals, new List<Account> { savings });

        Assert.Equal(150m, savings.Balance);
        Assert.Equal(150m, goals[0].Balance); // capped by what is free in the account
        Assert.Equal(0m, result.Moved);
    }
}

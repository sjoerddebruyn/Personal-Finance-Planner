namespace FinanceApp.Models;

public class Goal{
    public int Id {get; set;}
    public string Name {get; set;} = "";
    public string Description {get; set;} = "";
    // target amount for the goal
    public decimal GoalVal {get; set;}
    // money from the linked account that is set aside for this goal
    public decimal Balance {get; set;}
    // share (0-100) of each paycheck that is set aside for this goal
    public decimal ContributionPercent {get; set;}

    public int CustomerId {get; set;}
    public Customer Customer {get; set;} =  null!;

    // account that holds the money for this goal (nullable for goals created before accounts were linked)
    public int? AccountId {get; set;}
    public Account? Account {get; set;}
}

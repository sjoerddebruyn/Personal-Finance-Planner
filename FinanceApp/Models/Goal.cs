namespace FinanceApp.Models;

public class Goal{
    public int Id {get; set;}
    public string Name {get; set;}
    public string Description {get; set;}
    public decimal GoalVal {get; set;}
    public decimal Balance {get; set;}

    public int CustomerId {get; set;}
    public Customer Customer {get; set;} =  null!;

    // add account level info?
}



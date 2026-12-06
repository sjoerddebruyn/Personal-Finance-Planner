namespace FinanceApp.Models;

public class Statement{
    public int Id {get; set;}
    // type of statement: income, expense
    public string StatementType {get; set;}
    // name of statement (rent)
    public string Name {get; set;}
    public string Description {get; set;}
    public decimal Balance {get; set;}
    // for one time expenses or revenue - would disable the frequency column
    public bool OneTime {get; set;}
    // frequency of statement (monthly, annual) - useful for 
    public string Frequency {get; set;}
    // first pay date (or the date of a one-time statement); recurring payments repeat from here.
    // null means unknown: the forecast then anchors it on the forecast start date
    public DateTime? StartDate {get; set;}

    // spending category (Groceries, Housing...). Only used for expenses; null means uncategorized
    public int? CategoryId {get; set;}
    public Category? Category {get; set;}

    // Account id to where the money will come from or go
    public int AccountId {get; set;}
    // potential addition: have multiple accounts and a contribution percentage per account
    // public int Percent {}

    // tie the request to a customer
    public int CustomerId {get; set;}
    public Customer Customer {get; set;} =  null!;
}
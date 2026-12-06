namespace FinanceApp.Models;

public class Account{
    public int Id {get; set;}
    public string AccountType {get; set;} = "";
    public string Name {get; set;} = "";
    public string Description {get; set;} = "";
    public decimal Balance {get; set;} = 0;
    public decimal Rate {get; set;} = 0;
    public DateTime OpenedOn {get; set;} = DateTime.UtcNow;
    // Uninvested cash in an Investment/Retirement account that has holdings.
    // For those accounts Balance = Cash + market value of the holdings (see Services/Portfolio.cs).
    public decimal Cash {get; set;} = 0;

    public int CustomerId {get; set;}
    public Customer Customer {get; set;} = null!;
}
namespace FinanceApp.Models;

// A spending category such as "Groceries" or "Housing". Each customer has their own list,
// so they can rename, add or remove categories without affecting anyone else.
public class Category{
    public int Id {get; set;}
    public string Name {get; set;} = "";
    // Most the customer wants to spend in this category per calendar month.
    // null means "no budget set": spending is still tracked, just not compared to a limit.
    public decimal? MonthlyBudget {get; set;}

    public int CustomerId {get; set;}
    public Customer Customer {get; set;} = null!;
}

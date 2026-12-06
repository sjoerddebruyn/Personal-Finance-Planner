namespace FinanceApp.Models;

public class Customer{
    public int Id {get; set;}
    public required string Name {get; set;} = "";
    public required string Email {get; set;} = "";

    // The salted hash of the customer's password (see Services/Passwords.cs), never the password
    // itself. Null for customers who registered before passwords were added: they choose one
    // the next time they sign in.
    public string? PasswordHash {get; set;}

    public List<Account> Accounts = new();
}
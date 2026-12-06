using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Accounts;

public enum AccountKind {Checking, Savings, Credit, Investment, Loan, Retirement}

public class IndexModel : PageModel
{
    private readonly AppDbContext _db;
    public IndexModel(AppDbContext db)
    {
        _db = db;
    }

    [BindProperty(SupportsGet = true)]
    public int CustomerId { get; set; }

    [BindProperty, Required]
    public string AccountType {get; set;}

    [BindProperty, Required]
    public string Name {get; set;}

    [BindProperty, Required]
    public string Description {get; set;}

    [BindProperty, Required]
    public decimal Balance {get; set;}
    
    [BindProperty, Required]
    // add in a base year or range of years
    public DateTime OpenedOn {get; set;}

    [BindProperty, Required]
    public decimal Rate {get; set;}

    public decimal TotalFor(string type) => Accounts.Where(a => a.AccountType== type).Sum(a => a.Balance);
    
    public decimal TotalNetworth() => (Accounts.Where(a => a.AccountType == "Checking").Sum(a => a.Balance) 
    + Accounts.Where(a => a.AccountType == "Savings").Sum(a => a.Balance)) - (Accounts.Where(a => a.AccountType == "Credit").Sum(a => a.Balance) 
    + Accounts.Where(a => a.AccountType == "Loan").Sum(a => a.Balance));
    
    public decimal TotalAssests() => (Accounts.Where(a => a.AccountType == "Checking").Sum(a => a.Balance) 
    + Accounts.Where(a => a.AccountType == "Savings").Sum(a => a.Balance) 
    + Accounts.Where(a => a.AccountType == "Investment").Sum(a => a.Balance));
    
    public decimal TotalLiabilities() => (Accounts.Where(a => a.AccountType == "Credit").Sum(a => a.Balance) 
    + Accounts.Where(a => a.AccountType == "Loan").Sum(a => a.Balance));

    public List<Account> Accounts { get; set; } = new();

    public SelectList AccountOptions => new(Enum.GetNames<AccountKind>());

    public async Task<IActionResult> OnGetAsync()
    {    
        if (CustomerId == 0)
        {
            return RedirectToPage("/Customers/Index");
        }

        Accounts = await _db.Accounts
            .Where(a => a.CustomerId == CustomerId)
            .ToListAsync();

        return Page();
    }

    public async Task<IActionResult> OnPostAddAsync()
    {
        if (!ModelState.IsValid)
        {
            Accounts = await _db.Accounts
                .Where(a => a.CustomerId == CustomerId)
                .ToListAsync();
            return Page();
        }

        _db.Accounts.Add(new Account {
            AccountType = AccountType, 
            Balance = Balance, 
            Rate = Rate,
            Name = Name,
            Description = Description,
            OpenedOn = OpenedOn, 
            CustomerId = CustomerId
            });
        await _db.SaveChangesAsync();

        return RedirectToPage(new { customerId = CustomerId });    
    }
}
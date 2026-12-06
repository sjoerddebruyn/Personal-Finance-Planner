using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
namespace FinanceApp.Pages.Goals;

public class IndexModel : PageModel
{
    private readonly AppDbContext _db;
    public IndexModel(AppDbContext db){
        _db = db;
    }

    [BindProperty(SupportsGet = true)]
    public int CustomerId { get; set; }

    [BindProperty]
    public string Name { get; set; }

    [BindProperty]
    public string Description { get; set; }

    [BindProperty]
    public decimal GoalVal { get; set; }

    [BindProperty]
    public decimal Balance { get; set; }

    [BindProperty]
    public string Account { get; set; }

    // move the following three methods to a service (used in accounts as well)
    public decimal TotalFor(string type) => Accounts.Where(a => a.AccountType== type).Sum(a => a.Balance);
    
    public decimal TotalNetworth() => (Accounts.Where(a => a.AccountType == "Checking").Sum(a => a.Balance) 
    + Accounts.Where(a => a.AccountType == "Savings").Sum(a => a.Balance)) - (Accounts.Where(a => a.AccountType == "Credit").Sum(a => a.Balance) 
    + Accounts.Where(a => a.AccountType == "Loan").Sum(a => a.Balance));
    
    public decimal TotalAssests() => (Accounts.Where(a => a.AccountType == "Checking").Sum(a => a.Balance) 
    + Accounts.Where(a => a.AccountType == "Savings").Sum(a => a.Balance) 
    + Accounts.Where(a => a.AccountType == "Investment").Sum(a => a.Balance));
    

    // not initially binded to an account, but will have its own statement which can have an account

    public List<Account> Accounts { get; set; } = new();
    public List<Goal> Goals { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(){
        if (CustomerId == 0)
        {
            return RedirectToPage("/Customers/Index");
        }

        // need to add retrieval criteria 
        Goals = await _db.Goals.ToListAsync();
        
        Accounts = await _db.Accounts
        .Where(a => a.CustomerId == CustomerId)
        .ToListAsync();

        return Page();
    }

    public async Task<IActionResult> OnPostAddAsync()
    {
        if (!ModelState.IsValid)
        {
            Goals = await _db.Goals
                .ToListAsync();

            Accounts = await _db.Accounts
            .Where(a => a.CustomerId == CustomerId)
            .ToListAsync();
            return Page();
        }

        // validation check to ensure no overdraft on account by request
        // could be an idea to create statements that auto contribute to the goals
        // just would be weird if a goal is complete or deleted

        _db.Goals.Add(new Goal{
            Name = Name,
            Description = Description,
            GoalVal = GoalVal,
            Balance = Balance, 
            CustomerId = CustomerId
            });
        await _db.SaveChangesAsync();

        return RedirectToPage(new {customerId = CustomerId});
    }
}

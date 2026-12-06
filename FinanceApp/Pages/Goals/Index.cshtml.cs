using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Models;
using FinanceApp.Services;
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

    public decimal TotalFor(string type) => NetWorth.TotalFor(Accounts, type);
    public decimal TotalNetworth() => NetWorth.Total(Accounts);
    public decimal TotalAssests() => NetWorth.TotalAssets(Accounts);

    // not initially binded to an account, but will have its own statement which can have an account

    public List<Account> Accounts { get; set; } = new();
    public List<Goal> Goals { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(){
        if (CustomerId == 0)
        {
            return RedirectToPage("/Customers/Index");
        }

        Goals = await _db.Goals
            .Where(g => g.CustomerId == CustomerId)
            .ToListAsync();
        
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
                .Where(g => g.CustomerId == CustomerId)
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

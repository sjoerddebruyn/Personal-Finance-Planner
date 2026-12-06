using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Models;
using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Accounts;

public enum AccountKind {Checking, Savings, Credit, Investment, Loan, Retirement}

public class IndexModel : CustomerPageModel
{
    private readonly AppDbContext _db;
    public IndexModel(AppDbContext db)
    {
        _db = db;
    }

    [BindProperty, Required, Display(Name = "Account type")]
    public string AccountType {get; set;}

    [BindProperty, Required]
    public string Name {get; set;}

    [BindProperty, Required]
    public string Description {get; set;}

    [BindProperty, Required]
    public decimal Balance {get; set;}
    
    [BindProperty, Required, DataType(DataType.Date), Display(Name = "Opened on")]
    // add in a base year or range of years
    public DateTime OpenedOn {get; set;} = DateTime.Today;

    [BindProperty, Required, Display(Name = "Rate (%)")]
    public decimal Rate {get; set;}

    public decimal TotalFor(string type) => NetWorth.TotalFor(Accounts, type);
    public decimal TotalNetworth() => NetWorth.Total(Accounts);
    public decimal TotalAssests() => NetWorth.TotalAssets(Accounts);
    public decimal TotalLiabilities() => NetWorth.TotalLiabilities(Accounts);

    public List<Account> Accounts { get; set; } = new();

    public SelectList AccountOptions => new(Enum.GetNames<AccountKind>());

    public async Task<IActionResult> OnGetAsync()
    {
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

        return RedirectToPage();    
    }

    // Deletes the account and the statements and holdings attached to it.
    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var account = await _db.Accounts
            .FirstOrDefaultAsync(a => a.Id == id && a.CustomerId == CustomerId);
        if (account != null)
        {
            var statements = _db.Statements.Where(s => s.AccountId == id && s.CustomerId == CustomerId);
            _db.Statements.RemoveRange(statements);
            _db.Holdings.RemoveRange(_db.Holdings.Where(h => h.AccountId == id && h.CustomerId == CustomerId));
            _db.Accounts.Remove(account);
            await _db.SaveChangesAsync();
        }

        return RedirectToPage();
    }
}

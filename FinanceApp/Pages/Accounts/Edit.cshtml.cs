using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Accounts;

public class EditModel : CustomerPageModel
{
    private readonly AppDbContext _db;
    public EditModel(AppDbContext db)
    {
        _db = db;
    }

    [BindProperty(SupportsGet = true)]
    public int Id { get; set; }

    [BindProperty, Required, Display(Name = "Account Type")]
    public string AccountType { get; set; } = "";

    [BindProperty, Required, StringLength(100)]
    public string Name { get; set; } = "";

    [BindProperty, StringLength(250)]
    public string? Description { get; set; }

    [BindProperty, Required]
    public decimal Balance { get; set; }

    [BindProperty, Required, Display(Name = "Rate (%)")]
    public decimal Rate { get; set; }

    [BindProperty, Required, DataType(DataType.Date), Display(Name = "Opened On")]
    public DateTime OpenedOn { get; set; }

    // Accounts with holdings get their balance from the Investments page (cash + holdings),
    // so the balance can't be typed here.
    public bool HasHoldings { get; set; }

    public SelectList AccountOptions => new(Enum.GetNames<AccountKind>());

    public async Task<IActionResult> OnGetAsync()
    {
        var account = await _db.Accounts
            .FirstOrDefaultAsync(a => a.Id == Id && a.CustomerId == CustomerId);
        if (account == null)
        {
            return RedirectToPage("/Accounts/Index");
        }

        HasHoldings = await _db.Holdings.AnyAsync(h => h.AccountId == account.Id);
        AccountType = account.AccountType;
        Name = account.Name;
        Description = account.Description;
        Balance = account.Balance;
        Rate = account.Rate;
        OpenedOn = account.OpenedOn;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var account = await _db.Accounts
            .FirstOrDefaultAsync(a => a.Id == Id && a.CustomerId == CustomerId);
        if (account == null)
        {
            return RedirectToPage("/Accounts/Index");
        }

        HasHoldings = await _db.Holdings.AnyAsync(h => h.AccountId == account.Id);
        if (HasHoldings)
        {
            // The disabled balance box isn't posted, so ignore whatever came in for it.
            ModelState.Remove(nameof(Balance));
            Balance = account.Balance;
            if (!Portfolio.CanHoldInvestments(AccountType))
            {
                ModelState.AddModelError(nameof(AccountType), "This account has holdings. Remove them on the Investments page before changing it to a type that can't hold stocks.");
            }
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        account.AccountType = AccountType;
        account.Name = Name;
        account.Description = Description ?? "";
        if (!HasHoldings) account.Balance = Balance;
        account.Rate = Rate;
        account.OpenedOn = OpenedOn;
        await _db.SaveChangesAsync();

        return RedirectToPage("/Accounts/Index");
    }
}

using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Statements;

public class IndexModel : CustomerPageModel
{
    private readonly AppDbContext _db;
    public IndexModel(AppDbContext db)
    {
        _db = db;
    }

    [BindProperty(SupportsGet = true)]
    public int AccountId { get; set; }

    [BindProperty, Required, Display(Name = "Statement Type")]
    public string StatementType { get; set; } = "";

    [BindProperty, Required, StringLength(100)]
    public string Name { get; set; } = "";

    [BindProperty, StringLength(250)]
    public string? Description { get; set; }

    [BindProperty, Required, Display(Name = "Amount")]
    public decimal Balance { get; set; }

    [BindProperty, Display(Name = "One-time")]
    public bool OneTime { get; set; }

    [BindProperty]
    public string? Frequency { get; set; }

    [BindProperty, DataType(DataType.Date), Display(Name = "First pay date")]
    public DateTime? StartDate { get; set; } = DateTime.Today;

    public Account? Account { get; set; }
    public List<Statement> Statements { get; set; } = new();
    public List<Account> AccountChoices { get; set; } = new();

    public SelectList TypeOptions => new(Enum.GetNames<StatementKind>());
    public SelectList FrequencyOptions => new(Enum.GetNames<StatementFrequency>());

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await LoadAsync())
        {
            return RedirectToPage("/Accounts/Index");
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAddAsync()
    {
        if (!await LoadAsync())
        {
            return RedirectToPage("/Accounts/Index");
        }

        if (!OneTime && string.IsNullOrWhiteSpace(Frequency))
        {
            ModelState.AddModelError(nameof(Frequency), "Select a frequency.");
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        _db.Statements.Add(new Statement
        {
            StatementType = StatementType,
            Name = Name,
            Description = Description ?? "",
            Balance = Balance,
            OneTime = OneTime,
            Frequency = OneTime ? "Once" : Frequency!,
            StartDate = StartDate?.Date,
            CustomerId = CustomerId,
            AccountId = AccountId
        });
        await _db.SaveChangesAsync();

        return RedirectToPage(new { accountId = AccountId });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        if (!await LoadAsync())
        {
            return RedirectToPage("/Accounts/Index");
        }

        var statement = Statements.FirstOrDefault(s => s.Id == id);
        if (statement != null)
        {
            _db.Statements.Remove(statement);
            await _db.SaveChangesAsync();
        }

        return RedirectToPage(new { accountId = AccountId });
    }

    // Loads the account (verifying it belongs to the customer) and its statements.
    // With no account in the URL (e.g. from the nav tab) it picks the customer's first account.
    private async Task<bool> LoadAsync()
    {
        AccountChoices = await _db.Accounts
            .Where(a => a.CustomerId == CustomerId)
            .OrderBy(a => a.Name)
            .ToListAsync();
        if (AccountId == 0) AccountId = AccountChoices.FirstOrDefault()?.Id ?? 0;
        if (AccountId == 0) return false;

        Account = await _db.Accounts
            .FirstOrDefaultAsync(a => a.Id == AccountId && a.CustomerId == CustomerId);
        if (Account == null) return false;

        Statements = await _db.Statements
            .Where(s => s.CustomerId == CustomerId && s.AccountId == AccountId)
            .ToListAsync();
        return true;
    }
}
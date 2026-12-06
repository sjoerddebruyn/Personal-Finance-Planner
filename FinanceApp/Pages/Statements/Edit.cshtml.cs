using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Statements;

public class EditModel : PageModel
{
    private readonly AppDbContext _db;
    public EditModel(AppDbContext db)
    {
        _db = db;
    }

    [BindProperty(SupportsGet = true)]
    public int CustomerId { get; set; }

    [BindProperty(SupportsGet = true)]
    public int AccountId { get; set; }

    [BindProperty(SupportsGet = true)]
    public int Id { get; set; }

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
    public DateTime? StartDate { get; set; }

    [BindProperty, Display(Name = "Account")]
    public int NewAccountId { get; set; }

    public SelectList TypeOptions => new(Enum.GetNames<StatementKind>());
    public SelectList FrequencyOptions => new(Enum.GetNames<StatementFrequency>());
    public SelectList AccountOptions { get; set; } = new(Array.Empty<object>());

    public async Task<IActionResult> OnGetAsync()
    {
        var statement = await FindAsync();
        if (statement == null) return BackToList();

        StatementType = statement.StatementType;
        Name = statement.Name;
        Description = statement.Description;
        Balance = statement.Balance;
        OneTime = statement.OneTime;
        Frequency = statement.OneTime ? null : statement.Frequency;
        StartDate = statement.StartDate;
        NewAccountId = statement.AccountId;
        await LoadAccountsAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var statement = await FindAsync();
        if (statement == null) return BackToList();

        if (!OneTime && string.IsNullOrWhiteSpace(Frequency))
        {
            ModelState.AddModelError(nameof(Frequency), "Select a frequency.");
        }

        // The statement may only be moved to another account of the same customer.
        bool accountOk = await _db.Accounts.AnyAsync(a => a.Id == NewAccountId && a.CustomerId == CustomerId);
        if (!accountOk)
        {
            ModelState.AddModelError(nameof(NewAccountId), "Select one of your accounts.");
        }

        if (!ModelState.IsValid)
        {
            await LoadAccountsAsync();
            return Page();
        }

        statement.StatementType = StatementType;
        statement.Name = Name;
        statement.Description = Description ?? "";
        statement.Balance = Balance;
        statement.OneTime = OneTime;
        statement.Frequency = OneTime ? "Once" : Frequency!;
        statement.StartDate = StartDate?.Date;
        statement.AccountId = NewAccountId;
        await _db.SaveChangesAsync();

        return RedirectToPage("/Statements/Index", new { customerId = CustomerId, accountId = NewAccountId });
    }

    private Task<Statement?> FindAsync() =>
        _db.Statements.FirstOrDefaultAsync(s =>
            s.Id == Id && s.CustomerId == CustomerId && s.AccountId == AccountId);

    private IActionResult BackToList() =>
        RedirectToPage("/Statements/Index", new { customerId = CustomerId, accountId = AccountId });

    private async Task LoadAccountsAsync()
    {
        var accounts = await _db.Accounts
            .Where(a => a.CustomerId == CustomerId)
            .OrderBy(a => a.Name)
            .Select(a => new { a.Id, Label = a.Name + " (" + a.AccountType + ")" })
            .ToListAsync();
        AccountOptions = new SelectList(accounts, "Id", "Label");
    }
}

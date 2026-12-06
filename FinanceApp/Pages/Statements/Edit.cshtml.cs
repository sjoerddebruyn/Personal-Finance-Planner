using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Statements;

public class EditModel : CustomerPageModel
{
    private readonly AppDbContext _db;
    public EditModel(AppDbContext db)
    {
        _db = db;
    }

    [BindProperty(SupportsGet = true)]
    public int AccountId { get; set; }

    [BindProperty(SupportsGet = true)]
    public int Id { get; set; }

    [BindProperty, Required(ErrorMessage = "Pick a type."), Display(Name = "Type")]
    public string StatementType { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Give it a name, like Rent or Salary."), StringLength(100)]
    public string Name { get; set; } = "";

    [BindProperty, StringLength(250), Display(Name = "Note (optional)")]
    public string? Description { get; set; }

    [BindProperty, Required(ErrorMessage = "Enter an amount above zero."), Display(Name = "Amount"),
     Range(0.01, 100_000_000, ErrorMessage = "Enter an amount above zero.")]
    public decimal Balance { get; set; }

    [BindProperty, Display(Name = "One-time")]
    public bool OneTime { get; set; }

    [BindProperty, Display(Name = "How often")]
    public string? Frequency { get; set; }

    [BindProperty, DataType(DataType.Date), Display(Name = "Next or first payment date")]
    public DateTime? StartDate { get; set; }

    [BindProperty, Display(Name = "Paid into or from")]
    public int NewAccountId { get; set; }

    public List<SelectListItem> TypeOptions => StatementText.TypeOptions(StatementType);
    public List<SelectListItem> FrequencyOptions => StatementText.FrequencyOptions(Frequency);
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
        // A one-time statement has no frequency; Monthly is pre-picked in case it is switched to "Repeats".
        Frequency = statement.OneTime ? nameof(StatementFrequency.Monthly) : statement.Frequency;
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
            ModelState.AddModelError(nameof(Frequency), "Pick how often it repeats.");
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

        return RedirectToPage("/Statements/Index", new { accountId = NewAccountId });
    }

    private Task<Statement?> FindAsync() =>
        _db.Statements.FirstOrDefaultAsync(s =>
            s.Id == Id && s.CustomerId == CustomerId && s.AccountId == AccountId);

    private IActionResult BackToList() =>
        RedirectToPage("/Statements/Index", new { accountId = AccountId });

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

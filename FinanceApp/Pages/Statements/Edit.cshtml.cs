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

    // Optional spending category; only kept for expenses (income has no category).
    [BindProperty, Display(Name = "Category")]
    public int? CategoryId { get; set; }

    [BindProperty, DataType(DataType.Date), Display(Name = "First pay date")]
    public DateTime? StartDate { get; set; }

    [BindProperty, Display(Name = "Account")]
    public int NewAccountId { get; set; }

    public SelectList TypeOptions => new(Enum.GetNames<StatementKind>());
    public SelectList FrequencyOptions => new(Enum.GetNames<StatementFrequency>());
    public SelectList CategoryOptions { get; set; } = new(Array.Empty<object>());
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
        CategoryId = statement.CategoryId;
        await LoadAccountsAsync();
        await LoadCategoriesAsync();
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

        await ValidateCategoryAsync();

        if (!ModelState.IsValid)
        {
            await LoadAccountsAsync();
            await LoadCategoriesAsync();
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
        statement.CategoryId = CategoryId;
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

    // A category is only kept for expenses, and must be one of this customer's own categories
    // (the id comes from the browser, so we check it rather than trust it).
    private async Task ValidateCategoryAsync()
    {
        if (StatementType == nameof(StatementKind.Income)) CategoryId = null;
        if (CategoryId != null &&
            !await _db.Categories.AnyAsync(c => c.Id == CategoryId && c.CustomerId == CustomerId))
        {
            ModelState.AddModelError(nameof(CategoryId), "Select one of your categories.");
        }
    }

    private async Task LoadCategoriesAsync()
    {
        var categories = await _db.Categories
            .Where(c => c.CustomerId == CustomerId)
            .OrderBy(c => c.Name)
            .ToListAsync();
        CategoryOptions = new SelectList(categories, nameof(Category.Id), nameof(Category.Name));
    }
}

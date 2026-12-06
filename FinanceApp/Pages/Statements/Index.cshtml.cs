using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Models;
using FinanceApp.Services;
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

    [BindProperty, Required(ErrorMessage = "Pick a type."), Display(Name = "Type")]
    public string StatementType { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Give it a name, like Rent or Salary."), StringLength(100)]
    public string Name { get; set; } = "";

    [BindProperty, StringLength(250), Display(Name = "Note (optional)")]
    public string? Description { get; set; }

    // Range makes sure the amount is positive: the type, not the sign, decides whether money comes in or goes out.
    [BindProperty, Required(ErrorMessage = "Enter an amount above zero."), Display(Name = "Amount"),
     Range(0.01, 100_000_000, ErrorMessage = "Enter an amount above zero.")]
    // Nullable so the box starts empty (showing its placeholder) instead of "0.00".
    public decimal? Balance { get; set; }

    [BindProperty, Display(Name = "One-time")]
    public bool OneTime { get; set; }

    // Most bills and paychecks are monthly, so the form starts there.
    [BindProperty, Display(Name = "How often")]
    public string? Frequency { get; set; } = nameof(StatementFrequency.Monthly);

    // Optional spending category; only kept for expenses (income has no category).
    [BindProperty, Display(Name = "Category")]
    public int? CategoryId { get; set; }

    [BindProperty, DataType(DataType.Date), Display(Name = "Next or first payment date")]
    public DateTime? StartDate { get; set; } = DateTime.Today;

    public Account? Account { get; set; }
    public List<Statement> Statements { get; set; } = new();
    public List<Account> AccountChoices { get; set; } = new();

    public List<SelectListItem> TypeOptions => StatementText.TypeOptions(StatementType);
    public List<SelectListItem> FrequencyOptions => StatementText.FrequencyOptions(Frequency);

    // The list is split in two, and each half has a monthly total, so the page answers
    // "what comes in, what goes out, and what is left?" at a glance.
    public List<Statement> MoneyIn => Statements.Where(Forecasting.IsIncome).OrderBy(s => s.Name).ToList();
    public List<Statement> MoneyOut => Statements.Where(s => !Forecasting.IsIncome(s)).OrderBy(s => s.Name).ToList();
    public decimal MonthlyIn => MoneyIn.Sum(StatementText.PerMonth);
    public decimal MonthlyOut => MoneyOut.Sum(StatementText.PerMonth);
    public decimal MonthlyNet => MonthlyIn - MonthlyOut;
    public SelectList CategoryOptions { get; set; } = new(Array.Empty<object>());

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
            ModelState.AddModelError(nameof(Frequency), "Pick how often it repeats.");
        }

        await ValidateCategoryAsync();

        if (!ModelState.IsValid)
        {
            return Page();
        }

        _db.Statements.Add(new Statement
        {
            StatementType = StatementType,
            Name = Name,
            Description = Description ?? "",
            Balance = Balance!.Value,
            OneTime = OneTime,
            Frequency = OneTime ? "Once" : Frequency!,
            StartDate = StartDate?.Date,
            CategoryId = CategoryId,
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
            .Include(s => s.Category)   // also load each statement's category, for the table
            .Where(s => s.CustomerId == CustomerId && s.AccountId == AccountId)
            .ToListAsync();
        await LoadCategoriesAsync();
        return true;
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

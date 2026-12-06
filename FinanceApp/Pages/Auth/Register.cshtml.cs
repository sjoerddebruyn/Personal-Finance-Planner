using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Models;
using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Auth;

public class RegisterModel : PageModel
{
    private readonly AppDbContext _db;
    public RegisterModel(AppDbContext db) => _db = db;

    [BindProperty, Required, StringLength(100)]
    public string Name { get; set; } = "";

    [BindProperty, Required, EmailAddress]
    public string Email { get; set; } = "";

    [BindProperty, Required, DataType(DataType.Password)]
    [StringLength(Passwords.MaxLength, MinimumLength = Passwords.MinLength,
        ErrorMessage = "Use at least {2} characters.")]
    public string Password { get; set; } = "";

    // [Compare] checks that both boxes match, so a typo doesn't lock you out of a new account.
    [BindProperty, Required, DataType(DataType.Password), Display(Name = "Confirm password")]
    [Compare(nameof(Password), ErrorMessage = "The passwords don't match.")]
    public string ConfirmPassword { get; set; } = "";

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToPage("/Dashboard/Index");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();

        var email = Email.Trim();
        if (await _db.Customers.AnyAsync(c => c.Email == email))
        {
            ModelState.AddModelError(nameof(Email), "That email is already registered. Sign in instead.");
            return Page();
        }

        var customer = new Customer { Name = Name.Trim(), Email = email };
        customer.PasswordHash = Passwords.Hash(customer, Password);
        _db.Customers.Add(customer);
        await _db.SaveChangesAsync();

        // Give every new customer a starter list of spending categories to budget with.
        await BudgetRules.AddDefaultsAsync(_db, customer.Id);

        // Sign the new customer straight in, so they land on their (empty) accounts page.
        await CustomerAuth.SignInAsync(HttpContext, customer, rememberMe: false);
        return RedirectToPage("/Accounts/Index");
    }
}

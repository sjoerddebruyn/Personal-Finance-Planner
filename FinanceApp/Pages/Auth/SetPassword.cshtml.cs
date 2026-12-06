using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Auth;

// For customers who registered before passwords existed. The sign-in page sends them here the
// first time they sign in, and they choose a password. It only works while the account still
// has no password: once one is set, this page refuses and they must use the normal sign-in.
public class SetPasswordModel : PageModel
{
    private readonly AppDbContext _db;
    public SetPasswordModel(AppDbContext db) => _db = db;

    [BindProperty(SupportsGet = true)]
    public string Email { get; set; } = "";

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    [BindProperty, Required, DataType(DataType.Password), Display(Name = "New password")]
    [StringLength(Passwords.MaxLength, MinimumLength = Passwords.MinLength,
        ErrorMessage = "Use at least {2} characters.")]
    public string Password { get; set; } = "";

    [BindProperty, Required, DataType(DataType.Password), Display(Name = "Confirm password")]
    [Compare(nameof(Password), ErrorMessage = "The passwords don't match.")]
    public string ConfirmPassword { get; set; } = "";

    public async Task<IActionResult> OnGetAsync()
    {
        if (await FindPasswordlessCustomerAsync() == null) return RedirectToPage("Login");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var customer = await FindPasswordlessCustomerAsync();
        if (customer == null) return RedirectToPage("Login");
        if (!ModelState.IsValid) return Page();

        customer.PasswordHash = Passwords.Hash(customer, Password);
        await _db.SaveChangesAsync();

        await CustomerAuth.SignInAsync(HttpContext, customer, rememberMe: false);
        if (!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl)) return LocalRedirect(ReturnUrl);
        return RedirectToPage("/Dashboard/Index");
    }

    private Task<Models.Customer?> FindPasswordlessCustomerAsync()
    {
        var email = Email.Trim();
        return _db.Customers.FirstOrDefaultAsync(c => c.Email == email && c.PasswordHash == null);
    }
}

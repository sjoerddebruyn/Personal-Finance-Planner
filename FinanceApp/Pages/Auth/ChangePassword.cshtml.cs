using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinanceApp.Pages.Auth;

// [Authorize] = only signed-in customers can open this page. (The other customer pages get
// this from AuthorizeFolder in Program.cs; the Auth folder can't, because Login must stay open.)
[Authorize]
public class ChangePasswordModel : CustomerPageModel
{
    private readonly AppDbContext _db;
    public ChangePasswordModel(AppDbContext db) => _db = db;

    // False for an account from before passwords existed, which has no current password to ask for.
    public bool HasPassword { get; private set; }

    public bool Saved { get; private set; }

    [BindProperty, DataType(DataType.Password), Display(Name = "Current password")]
    public string? CurrentPassword { get; set; }

    [BindProperty, Required, DataType(DataType.Password), Display(Name = "New password")]
    [StringLength(Passwords.MaxLength, MinimumLength = Passwords.MinLength,
        ErrorMessage = "Use at least {2} characters.")]
    public string NewPassword { get; set; } = "";

    [BindProperty, Required, DataType(DataType.Password), Display(Name = "Confirm new password")]
    [Compare(nameof(NewPassword), ErrorMessage = "The passwords don't match.")]
    public string ConfirmPassword { get; set; } = "";

    public async Task<IActionResult> OnGetAsync()
    {
        var customer = await _db.Customers.FindAsync(CustomerId);
        if (customer == null) return RedirectToPage("Login");
        HasPassword = customer.PasswordHash != null;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var customer = await _db.Customers.FindAsync(CustomerId);
        if (customer == null) return RedirectToPage("Login");
        HasPassword = customer.PasswordHash != null;

        // Asking for the current password means someone who walks up to a signed-in laptop
        // can't quietly take over the account.
        if (HasPassword)
        {
            var result = Passwords.Verify(customer, CurrentPassword ?? "");
            if (result is not (Passwords.Result.Ok or Passwords.Result.OkRehashNeeded))
                ModelState.AddModelError(nameof(CurrentPassword), "That isn't your current password.");
        }
        if (!ModelState.IsValid) return Page();

        customer.PasswordHash = Passwords.Hash(customer, NewPassword);
        await _db.SaveChangesAsync();

        // The new hash changes the cookie's password stamp, which would sign this browser out
        // too. Sign in again (keeping "Keep me signed in" as it was) so only *other* browsers drop.
        var current = await HttpContext.AuthenticateAsync();
        await CustomerAuth.SignInAsync(HttpContext, customer, current.Properties?.IsPersistent ?? false);

        Saved = true;
        HasPassword = true;
        ModelState.Clear();
        CurrentPassword = NewPassword = ConfirmPassword = "";
        return Page();
    }
}

using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Auth;

public class LoginModel : PageModel
{
    private readonly AppDbContext _db;
    public LoginModel(AppDbContext db) => _db = db;

    [BindProperty, Required, EmailAddress]
    public string Email { get; set; } = "";

    // [DataType(Password)] makes the tag helper render <input type="password">, so the
    // browser shows dots and password managers recognise the field.
    [BindProperty, Required, DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [BindProperty, Display(Name = "Keep me signed in")]
    public bool RememberMe { get; set; }

    // When a signed-out visitor opens a protected page, the cookie handler sends them here
    // with ?ReturnUrl=/Goals so we can send them back after they sign in.
    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToPage("/Dashboard/Index");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();

        var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Email == Email.Trim());

        switch (Passwords.Verify(customer, Password))
        {
            case Passwords.Result.Wrong:
                // One message for both "no such email" and "wrong password", so the form
                // doesn't tell a stranger which emails have accounts here.
                ModelState.AddModelError("", "Email or password is incorrect.");
                return Page();

            case Passwords.Result.NoPasswordSet:
                // An account from before passwords existed: send them to choose one.
                return RedirectToPage("SetPassword", new { email = customer!.Email, ReturnUrl });

            case Passwords.Result.OkRehashNeeded:
                // Password was right but hashed with older, weaker settings. We have the plain
                // password in hand right now, so quietly store a fresh hash.
                customer!.PasswordHash = Passwords.Hash(customer, Password);
                await _db.SaveChangesAsync();
                break;
        }

        await CustomerAuth.SignInAsync(HttpContext, customer!, RememberMe);

        // Only follow local URLs, so a link like ?ReturnUrl=https://evil.example can't bounce users off-site.
        if (!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl)) return LocalRedirect(ReturnUrl);
        return RedirectToPage("/Dashboard/Index");
    }
}

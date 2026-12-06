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
        if (customer == null)
        {
            ModelState.AddModelError(nameof(Email), "No customer with that email.");
            return Page();
        }

        await CustomerAuth.SignInAsync(HttpContext, customer, RememberMe);

        // Only follow local URLs, so a link like ?ReturnUrl=https://evil.example can't bounce users off-site.
        if (!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl)) return LocalRedirect(ReturnUrl);
        return RedirectToPage("/Dashboard/Index");
    }
}

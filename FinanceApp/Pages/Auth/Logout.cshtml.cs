using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FinanceApp.Pages.Auth;

public class LogoutModel : PageModel
{
    // Sign-out is a POST (the nav's "Sign out" button submits a form with an anti-forgery token),
    // so another site can't sign you out just by linking to this URL.
    public async Task<IActionResult> OnPostAsync()
    {
        await CustomerAuth.SignOutAsync(HttpContext);
        return RedirectToPage("/Index");
    }
}

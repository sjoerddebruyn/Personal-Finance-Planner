using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FinanceApp.Pages;

// Base class for every page that shows one customer's data.
// CustomerId used to come from the URL (?customerId=3), which meant anyone could change the
// number and see someone else's accounts. Now it comes from the sign-in cookie, which the
// browser cannot forge because ASP.NET Core encrypts and signs it.
public abstract class CustomerPageModel : PageModel
{
    public int CustomerId => User.GetCustomerId();
}

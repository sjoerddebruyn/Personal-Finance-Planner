using System.ComponentModel.DataAnnotations;
using FinanceApp.Data;
using FinanceApp.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Customers;

public class IndexModel : PageModel
{
    private readonly AppDbContext _db;

    public IndexModel(AppDbContext db)
    {
        _db = db;
    }

    [BindProperty, Required]
    public string Name {get; set;}

    [BindProperty, Required, EmailAddress]
    public string Email {get; set;}

    public List<Customer> Customers {get; set;} = new();

    // should be moved to a helper file - used in other files as well (accounts)
    public async Task OnGetAsync()
    {
        Customers = await _db.Customers.ToListAsync();
    }

    public async Task<IActionResult> OnPostRegisterAsync()
        {
            if(!ModelState.IsValid)
            {
                Customers = await _db.Customers.ToListAsync();
                return Page();
            }

            _db.Customers.Add(new Customer { Name = Name, Email = Email});
            await _db.SaveChangesAsync();

            return RedirectToPage();
        }

    public async Task<IActionResult> OnPostLoginAsync()
    {
        ModelState.Remove(nameof(Name)); // login only needs Email
        if (!ModelState.IsValid)
        {
            Customers = await _db.Customers.ToListAsync();
            return Page();
        }

        var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Email == Email);
        if (customer == null)
        {
            ModelState.AddModelError(nameof(Email), "No customer with that email.");
            Customers = await _db.Customers.ToListAsync();
            return Page();
        }

        return RedirectToPage("/Accounts/Index", new { customerId = customer.Id });
    }
}
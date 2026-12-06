using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FinanceApp.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace FinanceApp.Services;

// Everything to do with the sign-in cookie lives here, so pages never build claims themselves.
public static class CustomerAuth
{
    // Turns a customer into a ClaimsPrincipal and asks the cookie handler to write it into an
    // encrypted cookie. On every later request the cookie handler reads that cookie back and
    // fills HttpContext.User, which is how the app "remembers" who is signed in.
    public static Task SignInAsync(HttpContext http, Customer customer, bool rememberMe)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, customer.Id.ToString()),
            new(ClaimTypes.Name, customer.Name),
            new(ClaimTypes.Email, customer.Email),
            new(PasswordStampClaim, PasswordStamp(customer.PasswordHash)),
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

        var properties = new AuthenticationProperties
        {
            // Persistent = the cookie survives closing the browser (until it expires).
            // Not persistent = a session cookie that disappears when the browser closes.
            IsPersistent = rememberMe,
        };

        return http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), properties);
    }

    // A short fingerprint of the password hash, stored in the cookie. Program.cs compares it with
    // the database on every request: when the password changes, the fingerprint no longer
    // matches and every *other* browser that was signed in gets signed out. (The browser that
    // made the change is signed in again with the new fingerprint.)
    public const string PasswordStampClaim = "FinanceApp:PasswordStamp";

    public static string PasswordStamp(string? passwordHash) =>
        string.IsNullOrEmpty(passwordHash)
            ? ""
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash)))[..16];

    public static Task SignOutAsync(HttpContext http) =>
        http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

    // Reads the customer id back out of the signed-in user's claims; 0 when nobody is signed in.
    public static int GetCustomerId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
}

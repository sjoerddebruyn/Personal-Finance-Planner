using FinanceApp.Models;
using Microsoft.AspNetCore.Identity;

namespace FinanceApp.Services;

// All password handling lives here, so no page ever touches a raw hash.
//
// We never store the password itself. We store a *hash*: a one-way scramble of the password.
// At sign-in we hash what was typed and compare. If the database ever leaked, the attacker
// would see only hashes, which can't be turned back into passwords.
//
// PasswordHasher comes with ASP.NET Core (the same one ASP.NET Core Identity uses). It:
//   - adds a random "salt" per password, so two people with the same password get different
//     hashes and precomputed lookup tables are useless;
//   - runs PBKDF2 with SHA-512 hundreds of thousands of times, so each guess is slow for an
//     attacker (but still only milliseconds for one honest sign-in);
//   - writes a version marker into the hash, so stronger settings can be rolled out later.
public static class Passwords
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    private static readonly PasswordHasher<Customer> Hasher = new();

    // A throwaway hash used when the email doesn't exist (see Verify below).
    private static readonly string DummyHash = Hasher.HashPassword(null!, "not-a-real-password");

    public enum Result
    {
        Wrong,          // email unknown or password doesn't match
        Ok,
        OkRehashNeeded, // correct, but hashed with older settings: save a fresh hash
        NoPasswordSet,  // account was created before passwords existed
    }

    public static string Hash(Customer customer, string password) =>
        Hasher.HashPassword(customer, password);

    public static Result Verify(Customer? customer, string password)
    {
        if (customer == null)
        {
            // Still do the slow hash work, so "unknown email" takes as long as "wrong password".
            // Otherwise someone could time the response to find out which emails are registered.
            Hasher.VerifyHashedPassword(null!, DummyHash, password);
            return Result.Wrong;
        }

        if (string.IsNullOrEmpty(customer.PasswordHash)) return Result.NoPasswordSet;

        return Hasher.VerifyHashedPassword(customer, customer.PasswordHash, password) switch
        {
            PasswordVerificationResult.Success => Result.Ok,
            PasswordVerificationResult.SuccessRehashNeeded => Result.OkRehashNeeded,
            _ => Result.Wrong,
        };
    }
}

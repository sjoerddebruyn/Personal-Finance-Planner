using FinanceApp.Models;
using FinanceApp.Services;

namespace FinanceApp.Tests;

public class PasswordsTests
{
    private static Customer NewCustomer(string? password = null)
    {
        var c = new Customer { Id = 1, Name = "Test", Email = "test@example.com" };
        if (password != null) c.PasswordHash = Passwords.Hash(c, password);
        return c;
    }

    [Fact]
    public void Hash_never_contains_the_password()
    {
        var c = NewCustomer("correct horse battery");
        Assert.DoesNotContain("correct horse battery", c.PasswordHash);
    }

    [Fact]
    public void Same_password_gives_different_hashes_because_of_the_salt()
    {
        var a = NewCustomer("same-password");
        var b = NewCustomer("same-password");
        Assert.NotEqual(a.PasswordHash, b.PasswordHash);
    }

    [Fact]
    public void Right_password_is_accepted() =>
        Assert.Equal(Passwords.Result.Ok, Passwords.Verify(NewCustomer("s3cret-pass"), "s3cret-pass"));

    [Theory]
    [InlineData("s3cret-Pass")]
    [InlineData("s3cret-pass ")]
    [InlineData("")]
    public void Wrong_password_is_rejected(string attempt) =>
        Assert.Equal(Passwords.Result.Wrong, Passwords.Verify(NewCustomer("s3cret-pass"), attempt));

    [Fact]
    public void Unknown_customer_is_rejected() =>
        Assert.Equal(Passwords.Result.Wrong, Passwords.Verify(null, "anything"));

    [Fact]
    public void Account_from_before_passwords_reports_no_password_set() =>
        Assert.Equal(Passwords.Result.NoPasswordSet, Passwords.Verify(NewCustomer(), "anything"));

    [Fact]
    public void Password_stamp_changes_when_the_password_changes()
    {
        var c = NewCustomer("first-password");
        var before = CustomerAuth.PasswordStamp(c.PasswordHash);
        c.PasswordHash = Passwords.Hash(c, "second-password");
        Assert.NotEqual(before, CustomerAuth.PasswordStamp(c.PasswordHash));
        Assert.Equal("", CustomerAuth.PasswordStamp(null));
    }
}

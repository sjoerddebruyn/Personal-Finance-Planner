using FinanceApp.Models;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext>options) : base(options)
    {
    }

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Statement> Statements => Set<Statement>();
    public DbSet<Goal> Goals => Set<Goal>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Holding> Holdings => Set<Holding>();
    public DbSet<WatchlistItem> WatchlistItems => Set<WatchlistItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Deleting an account unlinks its goals instead of deleting them.
        modelBuilder.Entity<Goal>()
            .HasOne(g => g.Account)
            .WithMany()
            .HasForeignKey(g => g.AccountId)
            .OnDelete(DeleteBehavior.SetNull);

        // Same idea for categories: deleting one leaves its statements in place, uncategorized.
        modelBuilder.Entity<Statement>()
            .HasOne(s => s.Category)
            .WithMany()
            .HasForeignKey(s => s.CategoryId)
            .OnDelete(DeleteBehavior.SetNull);

        // Deleting an account deletes the holdings inside it.
        modelBuilder.Entity<Holding>()
            .HasOne(h => h.Account)
            .WithMany()
            .HasForeignKey(h => h.AccountId)
            .OnDelete(DeleteBehavior.Cascade);

        // A ticker appears at most once in a customer's watchlist.
        modelBuilder.Entity<WatchlistItem>()
            .HasIndex(w => new { w.CustomerId, w.Symbol })
            .IsUnique();
    }
}

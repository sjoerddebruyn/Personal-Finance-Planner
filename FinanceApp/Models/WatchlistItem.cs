namespace FinanceApp.Models;

// A ticker the customer wants to follow without owning it.
public class WatchlistItem
{
    public int Id { get; set; }
    public string Symbol { get; set; } = "";
    public DateTime AddedOn { get; set; } = DateTime.UtcNow;

    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
}

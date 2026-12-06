namespace FinanceApp.Models;

// One position inside an Investment or Retirement account, e.g. "12.5 shares of VTI".
public class Holding
{
    public int Id { get; set; }

    // Ticker symbol as the exchange lists it, stored upper-case (AAPL, VTI, BRK.B).
    public string Symbol { get; set; } = "";

    // Number of shares (or units). Decimal because many brokers sell fractional shares.
    public decimal Quantity { get; set; }

    // Average price paid per share. Quantity x AverageCost is what the position cost you,
    // which is what gain/loss is measured against.
    public decimal AverageCost { get; set; }

    // Last known market price per share and when we got it. Saved in the database so the app
    // still shows a value when the price service is off, slow, or out of free calls.
    public decimal? LastPrice { get; set; }
    public DateTime? PriceUpdatedAt { get; set; }

    // Change since yesterday's close, from the last quote (not saved for manual prices).
    public decimal? PreviousClose { get; set; }

    public int AccountId { get; set; }
    public Account Account { get; set; } = null!;

    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
}

using System.ComponentModel.DataAnnotations;

namespace FinanceApp.Pages.Investments;

// The fields of the "Add a holding" form. The attributes are validation rules that ASP.NET Core
// checks automatically when the form is posted; failures end up in ModelState.
public class HoldingInput
{
    [Required, Display(Name = "Account")]
    public int? AccountId { get; set; }

    // Letters, digits and . - only (AAPL, BRK.B, RDS-A), at most 12 characters.
    [Required, Display(Name = "Ticker"), RegularExpression(@"^\s*[A-Za-z0-9.\-]{1,12}\s*$", ErrorMessage = "Use the ticker symbol, e.g. AAPL or VTI.")]
    public string Symbol { get; set; } = "";

    [Required, Display(Name = "Shares"), Range(typeof(decimal), "0.000001", "1000000000", ErrorMessage = "Shares must be more than 0.")]
    public decimal? Quantity { get; set; }

    [Required, Display(Name = "Average cost per share"), Range(typeof(decimal), "0", "100000000", ErrorMessage = "Cost can't be negative.")]
    public decimal? AverageCost { get; set; }

    // Only needed when live prices are off (no API key) or the ticker isn't covered.
    [Display(Name = "Current price (optional)"), Range(typeof(decimal), "0", "100000000", ErrorMessage = "Price can't be negative.")]
    public decimal? ManualPrice { get; set; }
}

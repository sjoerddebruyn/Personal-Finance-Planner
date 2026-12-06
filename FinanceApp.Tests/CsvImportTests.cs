using System.Text;
using FinanceApp.Services;

namespace FinanceApp.Tests;

public class CsvImportTests
{
    // ---- amounts ----

    [Theory]
    [InlineData("1.234,56", DecimalStyle.Comma, 1234.56)]
    [InlineData("-12,50", DecimalStyle.Comma, -12.50)]
    [InlineData("€ 1.000", DecimalStyle.Comma, 1000)]
    [InlineData("+1,50", DecimalStyle.Comma, 1.50)]
    [InlineData("1,234.56", DecimalStyle.Dot, 1234.56)]
    [InlineData("$-45.00", DecimalStyle.Dot, -45.00)]
    [InlineData("(45.00)", DecimalStyle.Dot, -45.00)]
    [InlineData("12.50-", DecimalStyle.Dot, -12.50)]
    public void TryParseAmount_reads_european_and_us_numbers(string text, DecimalStyle style, double expected)
    {
        Assert.True(CsvImport.TryParseAmount(text, style, out var amount));
        Assert.Equal((decimal)expected, amount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1-2")]
    public void TryParseAmount_rejects_non_numbers(string text)
    {
        Assert.False(CsvImport.TryParseAmount(text, DecimalStyle.Comma, out _));
    }

    [Fact]
    public void DetectDecimalStyle_votes_on_the_last_separator()
    {
        Assert.Equal(DecimalStyle.Comma, CsvImport.DetectDecimalStyle(new[] { "1.234,56", "12,5", "1.000" }, ','));
        Assert.Equal(DecimalStyle.Dot, CsvImport.DetectDecimalStyle(new[] { "1,234.56", "12.50" }, ';'));
        // Only whole thousands: no vote, so fall back on the delimiter.
        Assert.Equal(DecimalStyle.Comma, CsvImport.DetectDecimalStyle(new[] { "1.000" }, ';'));
        Assert.Equal(DecimalStyle.Dot, CsvImport.DetectDecimalStyle(new[] { "1,000" }, ','));
    }

    // ---- reading rows ----

    [Fact]
    public void ReadRows_keeps_quoted_delimiters_quotes_and_line_breaks()
    {
        var rows = CsvImport.ReadRows("a,\"Smith, John\",\"say \"\"hi\"\"\"\r\n\r\nb,\"two\nlines\",c\n", ',');
        Assert.Equal(2, rows.Count);
        Assert.Equal(new[] { "a", "Smith, John", "say \"hi\"" }, rows[0]);
        Assert.Equal("two\nlines", rows[1][1]);
    }

    [Fact]
    public void DecodeText_falls_back_to_latin1_and_strips_bom()
    {
        Assert.Equal("Café", CsvImport.DecodeText(Encoding.Latin1.GetBytes("Café")));
        Assert.Equal("Café", CsvImport.DecodeText(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("Café")).ToArray()));
    }

    // ---- whole files, laid out like real bank exports ----

    // ING (Netherlands): semicolons, yyyyMMdd dates, positive amounts with an "Af Bij" column.
    private const string IngCsv =
        "\"Datum\";\"Naam / Omschrijving\";\"Rekening\";\"Tegenrekening\";\"Code\";\"Af Bij\";\"Bedrag (EUR)\";\"Mutatiesoort\";\"Mededelingen\"\n" +
        "\"20261201\";\"Albert Heijn 1234\";\"NL00INGB0001234567\";\"\";\"BA\";\"Af\";\"23,45\";\"Betaalautomaat\";\"Pasvolgnr: 001\"\n" +
        "\"20261125\";\"Werkgever BV\";\"NL00INGB0001234567\";\"NL11RABO0123456789\";\"GT\";\"Bij\";\"2.850,00\";\"Overschrijving\";\"Salaris november\"\n" +
        "\"broken\";\"Garbage line\";\"\";\"\";\"\";\"Af\";\"x\";\"\";\"\"\n";

    [Fact]
    public void Ing_file_is_detected_and_parsed()
    {
        var s = CsvImport.Detect(IngCsv).Settings;
        Assert.Equal(';', s.Delimiter);
        Assert.True(s.HasHeader);
        Assert.Equal("yyyyMMdd", s.DateFormat);
        Assert.Equal(DecimalStyle.Comma, s.DecimalStyle);
        Assert.Equal(SignMode.AmountWithDirection, s.SignMode);
        Assert.Equal((0, 1, 8, 6, 5), (s.DateColumn, s.NameColumn, s.DescriptionColumn, s.AmountColumn, s.DirectionColumn));

        var rows = CsvImport.Parse(IngCsv, s);
        Assert.True(rows[0].IsValid && rows[1].IsValid);
        Assert.False(rows[2].IsValid); // the broken line is reported, and didn't spoil detection
        Assert.Equal(new DateTime(2026, 12, 1), rows[0].Date);
        Assert.Equal("Albert Heijn 1234", rows[0].Name);
        Assert.Equal(-23.45m, rows[0].Amount);
        Assert.Equal(2850m, rows[1].Amount);
        Assert.Equal("Salaris november", rows[1].Description);
    }

    // Rabobank-style: comma separated, but amounts with comma decimals in quotes and a +/- sign.
    private const string RaboCsv =
        "\"IBAN/BBAN\",\"Munt\",\"Datum\",\"Rentedatum\",\"Bedrag\",\"Saldo na trn\",\"Naam tegenpartij\",\"Omschrijving-1\"\n" +
        "\"NL11RABO0123456789\",\"EUR\",\"2026-12-02\",\"2026-12-02\",\"-12,30\",\"+1.000,00\",\"NS Reizigers\",\"Treinkaartje\"\n" +
        "\"NL11RABO0123456789\",\"EUR\",\"2026-12-03\",\"2026-12-03\",\"+1,50\",\"+1.001,50\",\"Tikkie\",\"Koffie\"\n";

    [Fact]
    public void Rabobank_file_uses_comma_decimals_despite_comma_delimiter()
    {
        var s = CsvImport.Detect(RaboCsv).Settings;
        Assert.Equal(',', s.Delimiter);
        Assert.Equal((2, 4, 6, 7), (s.DateColumn, s.AmountColumn, s.NameColumn, s.DescriptionColumn));
        Assert.Equal(DecimalStyle.Comma, s.DecimalStyle);
        Assert.Equal((2, 4, 6, 7), (s.DateColumn, s.AmountColumn, s.NameColumn, s.DescriptionColumn));
        var rows = CsvImport.Parse(RaboCsv, s);
        Assert.Equal(new[] { -12.30m, 1.50m }, rows.Select(r => r.Amount!.Value));
    }

    // US-style: month-first dates, dot decimals, separate Debit and Credit columns.
    private const string UsCsv =
        "Date,Description,Debit,Credit,Balance\n" +
        "12/15/2026,\"AMAZON.COM, INC\",1234.56,,5000.00\n" +
        "12/01/2026,PAYROLL,,3200.00,6234.56\n";

    [Fact]
    public void Us_file_with_debit_and_credit_columns()
    {
        var detection = CsvImport.Detect(UsCsv);
        var s = detection.Settings;
        Assert.Equal(',', s.Delimiter);
        Assert.Equal("MM/dd/yyyy", s.DateFormat); // 15 can't be a month, so day-first is ruled out
        Assert.Equal(DecimalStyle.Dot, s.DecimalStyle);
        Assert.Equal(SignMode.DebitCredit, s.SignMode);

        var rows = CsvImport.Parse(UsCsv, s);
        Assert.Equal("AMAZON.COM, INC", rows[0].Name);
        Assert.Equal(-1234.56m, rows[0].Amount);
        Assert.Equal(3200m, rows[1].Amount);
        Assert.Equal(new DateTime(2026, 12, 15), rows[0].Date);
    }

    [Fact]
    public void Ambiguous_dates_pick_day_first_and_warn()
    {
        var csv = "Date;Name;Amount\n03/04/2026;Shop;-1,00\n05/06/2026;Shop;-2,00\n";
        var d = CsvImport.Detect(csv);
        Assert.Equal("dd/MM/yyyy", d.Settings.DateFormat);
        Assert.Contains(d.Warnings, w => w.Contains("day-month"));
    }

    [Fact]
    public void File_without_header_is_guessed_from_the_data()
    {
        var csv = "2026-12-01;Bakery downtown;-3,20\n2026-12-02;Salary;1500,00\n";
        var s = CsvImport.Detect(csv).Settings;
        Assert.False(s.HasHeader);
        Assert.Equal((0, 1, 2), (s.DateColumn, s.NameColumn, s.AmountColumn));
        Assert.Equal(2, CsvImport.Parse(csv, s).Count(r => r.IsValid));
    }

    [Fact]
    public void Bad_rows_are_kept_with_a_reason()
    {
        var csv = "Date;Name;Amount\n2026-12-01;Shop;-1,00\nnot a date;Shop;-2,00\n2026-12-03;Shop;\n";
        var rows = CsvImport.Parse(csv, CsvImport.Detect(csv).Settings);
        Assert.True(rows[0].IsValid);
        Assert.Contains("Date", rows[1].Error);
        Assert.Equal("No amount.", rows[2].Error);
        Assert.Equal(3, rows[1].Row);
    }
}

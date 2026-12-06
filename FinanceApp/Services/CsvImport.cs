using System.Globalization;
using System.Text;

namespace FinanceApp.Services;

// ------------------------------------------------------------------------------------------
// Reading bank statement CSV files.
//
// Every bank exports a slightly different CSV, so nothing here assumes one format:
//   * the column separator can be a comma, semicolon, tab or pipe (Dutch and German banks
//     usually use ';' because ',' is their decimal mark);
//   * amounts can be written "1.234,56" (European) or "1,234.56" (US/UK);
//   * dates can be 2026-12-06, 20261206, 06-12-2026, 06/12/2026, 12/06/2026, 06.12.2026 ...;
//   * the sign of an amount can be in the number itself (-12,50), in separate Debit and Credit
//     columns, or in a direction column such as ING's "Af Bij" (Af = out, Bij = in).
//
// The import page works in two steps. First Detect() makes a best guess for all of the above,
// then the user can correct any guess and Parse() turns the rows into transactions.
// Everything is a pure function (no database, no web), which is what makes it easy to unit test.
// ------------------------------------------------------------------------------------------

/// <summary>How the decimal mark is written in amounts.</summary>
public enum DecimalStyle
{
    /// <summary>1.234,56: comma is the decimal mark (most of continental Europe).</summary>
    Comma,
    /// <summary>1,234.56: dot is the decimal mark (US, UK).</summary>
    Dot
}

/// <summary>Where the file says whether money came in or went out.</summary>
public enum SignMode
{
    /// <summary>One amount column; negative means money out.</summary>
    SignedAmount,
    /// <summary>Two columns: one for money out (debit), one for money in (credit).</summary>
    DebitCredit,
    /// <summary>One positive amount column plus a column saying in or out (e.g. "Af"/"Bij").</summary>
    AmountWithDirection
}

/// <summary>Everything needed to read one particular bank's file. -1 means "no column".</summary>
public class CsvSettings
{
    public char Delimiter { get; set; } = ',';
    public bool HasHeader { get; set; } = true;
    public string DateFormat { get; set; } = "yyyy-MM-dd";
    public DecimalStyle DecimalStyle { get; set; } = DecimalStyle.Comma;
    public SignMode SignMode { get; set; } = SignMode.SignedAmount;

    public int DateColumn { get; set; } = -1;
    public int NameColumn { get; set; } = -1;
    public int DescriptionColumn { get; set; } = -1;
    public int AmountColumn { get; set; } = -1;     // SignedAmount and AmountWithDirection
    public int DebitColumn { get; set; } = -1;      // DebitCredit: money out
    public int CreditColumn { get; set; } = -1;     // DebitCredit: money in
    public int DirectionColumn { get; set; } = -1;  // AmountWithDirection
}

/// <summary>One line of the file after reading. Amount is negative for money out.</summary>
/// <param name="Row">Row number in the file as a person counts it (1 = first line), for error messages.</param>
/// <param name="Error">Why the row could not be read, or null if it was fine.</param>
public record CsvTransaction(int Row, DateTime? Date, string Name, string Description, decimal? Amount, string? Error)
{
    public bool IsValid => Error == null;
}

/// <summary>Result of Detect(): the guessed settings plus anything the user should double-check.</summary>
public record CsvDetection(CsvSettings Settings, List<string> Warnings);

public static class CsvImport
{
    /// <summary>The largest file the import page accepts, and the most rows it reads.</summary>
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxRows = 5000;

    public static readonly char[] Delimiters = { ',', ';', '\t', '|' };

    /// <summary>
    /// Date formats we try, in order of preference. When a file fits more than one (06/07/2026 is
    /// both 6 July and June 7) the earlier one wins and Detect() adds a warning so the user can switch.
    /// European day-first comes before US month-first because that is the more common bank export
    /// worldwide; either way the user can pick the other one on the page.
    /// </summary>
    public static readonly string[] DateFormats =
    {
        "yyyy-MM-dd", "yyyyMMdd", "dd-MM-yyyy", "dd/MM/yyyy", "dd.MM.yyyy",
        "MM/dd/yyyy", "MM-dd-yyyy", "yyyy/MM/dd", "dd-MM-yy", "dd/MM/yy", "MM/dd/yy"
    };

    // ---------------------------------------------------------------- reading the file

    /// <summary>
    /// Turns uploaded bytes into text. Most banks export UTF-8, but some still use the old Windows
    /// "ANSI" code page (Windows-1252 / Latin-1). Reading those as UTF-8 would turn "é" into "�",
    /// so if the bytes are not valid UTF-8 we fall back to Latin-1, which can decode any byte.
    /// </summary>
    public static string DecodeText(byte[] bytes)
    {
        try
        {
            // throwOnInvalidBytes: true makes the decoder complain instead of inserting "�".
            var text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
            return text.TrimStart('﻿'); // drop the byte-order mark Excel likes to add
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    /// <summary>
    /// Splits CSV text into rows of fields. Follows the usual CSV rules (RFC 4180): a field in
    /// double quotes may contain the delimiter, line breaks, and "" for a literal quote.
    /// We walk the text one character at a time and remember whether we are inside quotes;
    /// splitting on the delimiter with string.Split would break on "Smith, John".
    /// </summary>
    public static List<string[]> ReadRows(string text, char delimiter, int maxRows = MaxRows)
    {
        var rows = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;

        void EndField() { fields.Add(field.ToString().Trim()); field.Clear(); }
        void EndRow()
        {
            EndField();
            // Skip blank lines (a row with a single empty field).
            if (fields.Count > 1 || fields[0].Length > 0) rows.Add(fields.ToArray());
            fields.Clear();
        }

        for (int i = 0; i < text.Length && rows.Count < maxRows; i++)
        {
            char c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; } // "" -> "
                    else inQuotes = false;
                }
                else field.Append(c);
            }
            else if (c == '"') inQuotes = true;
            else if (c == delimiter) EndField();
            else if (c == '\r') { /* ignore; the \n that follows ends the row */ }
            else if (c == '\n') EndRow();
            else field.Append(c);
        }
        if (field.Length > 0 || fields.Count > 0) EndRow();
        return rows;
    }

    // ---------------------------------------------------------------- guessing the format

    /// <summary>
    /// Picks the delimiter that splits the first lines into the same number of columns (at least 2).
    /// A wrong delimiter usually gives 1 column, or a different count on each line.
    /// </summary>
    public static char DetectDelimiter(string text)
    {
        char best = ',';
        int bestScore = 0;
        foreach (var d in Delimiters)
        {
            var rows = ReadRows(text, d, maxRows: 20);
            if (rows.Count == 0) continue;
            int columns = rows[0].Length;
            if (columns < 2) continue;
            // Score: how many lines agree with the first line's column count, weighted by columns.
            int agreeing = rows.Count(r => r.Length == columns);
            int score = agreeing * 100 + columns;
            if (score > bestScore) { bestScore = score; best = d; }
        }
        return best;
    }

    /// <summary>
    /// Looks at a sample of amounts and decides which mark is the decimal one. The rule: the LAST
    /// separator in a number followed by exactly one or two digits is the decimal mark
    /// ("1.234,56" -> comma, "12.5" -> dot). Three digits after it ("1,234") is ambiguous, so it
    /// doesn't vote. The style with the most votes wins; with no votes we fall back to the
    /// delimiter: files using ';' are almost always European.
    /// </summary>
    public static DecimalStyle DetectDecimalStyle(IEnumerable<string> samples, char delimiter)
    {
        int comma = 0, dot = 0;
        foreach (var raw in samples)
        {
            var s = raw.Trim();
            int last = s.LastIndexOfAny(new[] { ',', '.' });
            if (last < 0) continue;
            int digitsAfter = s.Length - last - 1;
            if (digitsAfter is 1 or 2 && s[(last + 1)..].All(char.IsDigit))
            {
                if (s[last] == ',') comma++; else dot++;
            }
        }
        if (comma != dot) return comma > dot ? DecimalStyle.Comma : DecimalStyle.Dot;
        return delimiter == ',' ? DecimalStyle.Dot : DecimalStyle.Comma;
    }

    /// <summary>
    /// The format that reads the most samples (a stray broken line shouldn't spoil detection; at least
    /// half must fit). On a tie the earlier format in DateFormats wins and Ambiguous is true:
    /// dd/MM/yyyy and MM/dd/yyyy both fit when every day in the file is 12 or lower.
    /// </summary>
    public static (string? Format, bool Ambiguous) DetectDateFormat(IReadOnlyList<string> samples)
    {
        var nonEmpty = samples.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        if (nonEmpty.Count == 0) return (null, false);
        var scored = DateFormats
            .Select(f => (Format: f, Hits: nonEmpty.Count(s => TryParseDate(s, f, out _))))
            .Where(x => x.Hits * 2 >= nonEmpty.Count)
            .ToList();
        if (scored.Count == 0) return (null, false);
        int best = scored.Max(x => x.Hits);
        var winners = scored.Where(x => x.Hits == best).ToList(); // keeps DateFormats order
        return (winners[0].Format, winners.Count > 1);
    }

    /// <summary>
    /// Makes a complete first guess at how to read the file: delimiter, header row, which column is
    /// which (from header names in English, Dutch and German), date format and decimal style.
    /// </summary>
    public static CsvDetection Detect(string text)
    {
        var warnings = new List<string>();
        var settings = new CsvSettings { Delimiter = DetectDelimiter(text) };
        var rows = ReadRows(text, settings.Delimiter);
        if (rows.Count == 0)
        {
            warnings.Add("The file is empty.");
            return new CsvDetection(settings, warnings);
        }

        // A header row is made of labels, so none of its cells look like a date or an amount.
        var first = rows[0];
        settings.HasHeader = !first.Any(c => LooksLikeDate(c) || LooksLikeAmount(c));

        if (settings.HasHeader) GuessColumnsFromHeader(first, settings);
        var data = settings.HasHeader ? rows.Skip(1).ToList() : rows;
        if (!settings.HasHeader || settings.DateColumn < 0 || settings.AmountColumn < 0 && settings.DebitColumn < 0)
        {
            GuessColumnsFromData(data, settings);
        }

        string Cell(string[] r, int col) => col >= 0 && col < r.Length ? r[col] : "";
        var sample = data.Take(200).ToList();

        if (settings.DateColumn >= 0)
        {
            var (format, ambiguous) = DetectDateFormat(sample.Select(r => Cell(r, settings.DateColumn)).ToList());
            if (format != null) settings.DateFormat = format;
            else warnings.Add("Could not recognise the date format. Pick it below.");
            if (ambiguous)
                warnings.Add($"The dates could be read as day-month or month-day. We picked {format}; check the preview.");
        }

        var amountSamples = new[] { settings.AmountColumn, settings.DebitColumn, settings.CreditColumn }
            .Where(c => c >= 0)
            .SelectMany(c => sample.Select(r => Cell(r, c)));
        settings.DecimalStyle = DetectDecimalStyle(amountSamples, settings.Delimiter);

        return new CsvDetection(settings, warnings);
    }

    // Header names banks use, lower case. Checked with "contains", in this order of priority.
    private static readonly string[] DateNames = { "transactiedatum", "boekingsdatum", "buchungstag", "datum", "date", "posted", "booking" };
    private static readonly string[] NameNames = { "naam", "name", "payee", "tegenpartij", "counterparty", "begünstigter", "merchant", "omschrijving", "description" };
    private static readonly string[] DescriptionNames = { "mededelingen", "omschrijving", "description", "memo", "verwendungszweck", "reference", "notes" };
    private static readonly string[] AmountNames = { "bedrag", "amount", "betrag", "value", "transactiebedrag" };
    private static readonly string[] DirectionNames = { "af bij", "af/bij", "debit/credit", "credit/debit", "soll/haben", "direction" };
    private static readonly string[] DebitNames = { "debit", "withdrawal", "money out", "paid out", "uitgaven", "soll" };
    private static readonly string[] CreditNames = { "credit", "deposit", "money in", "paid in", "inkomsten", "haben" };

    private static void GuessColumnsFromHeader(string[] header, CsvSettings s)
    {
        var names = header.Select(h => h.Trim().ToLowerInvariant()).ToArray();
        var used = new HashSet<int>();

        int Find(string[] candidates)
        {
            foreach (var candidate in candidates)
                for (int i = 0; i < names.Length; i++)
                    if (!used.Contains(i) && names[i].Contains(candidate)) { used.Add(i); return i; }
            return -1;
        }

        // Direction first, so "Af Bij" is not mistaken for a debit or credit column.
        s.DirectionColumn = Find(DirectionNames);
        s.DateColumn = Find(DateNames);
        s.AmountColumn = Find(AmountNames);
        if (s.AmountColumn < 0)
        {
            s.DebitColumn = Find(DebitNames);
            s.CreditColumn = Find(CreditNames);
        }
        s.NameColumn = Find(NameNames);
        s.DescriptionColumn = Find(DescriptionNames);

        if (s.DebitColumn >= 0 && s.CreditColumn >= 0) s.SignMode = SignMode.DebitCredit;
        else if (s.AmountColumn >= 0 && s.DirectionColumn >= 0) s.SignMode = SignMode.AmountWithDirection;
        else s.SignMode = SignMode.SignedAmount;
    }

    /// <summary>Without (useful) headers: the first column full of dates is the date, the first full of
    /// amounts is the amount, and the column with the longest text is the name.</summary>
    private static void GuessColumnsFromData(List<string[]> data, CsvSettings s)
    {
        var sample = data.Take(50).ToList();
        if (sample.Count == 0) return;
        int columns = sample.Max(r => r.Length);
        bool All(int col, Func<string, bool> test) =>
            sample.All(r => col < r.Length && test(r[col]));

        if (s.DateColumn < 0)
            s.DateColumn = Enumerable.Range(0, columns).FirstOrDefault(c => All(c, LooksLikeDate), -1);
        if (s.AmountColumn < 0 && s.DebitColumn < 0)
        {
            s.AmountColumn = Enumerable.Range(0, columns)
                .FirstOrDefault(c => c != s.DateColumn && All(c, LooksLikeAmount) && sample.Any(r => r[c].IndexOfAny(new[] { ',', '.' }) >= 0), -1);
            s.SignMode = SignMode.SignedAmount;
        }
        if (s.NameColumn < 0)
        {
            s.NameColumn = Enumerable.Range(0, columns)
                .Where(c => c != s.DateColumn && c != s.AmountColumn)
                .OrderByDescending(c => sample.Average(r => c < r.Length ? r[c].Length : 0))
                .FirstOrDefault(-1);
        }
    }

    private static bool LooksLikeDate(string s) => DateFormats.Any(f => TryParseDate(s, f, out _));

    // A cell with letters in it ("Omschrijving-1") is a label, even if it contains a number.
    private static bool LooksLikeAmount(string s) =>
        s.Trim().Length > 0 && !s.Any(char.IsLetter) && (TryParseAmount(s, DecimalStyle.Comma, out _) || TryParseAmount(s, DecimalStyle.Dot, out _))
        && !LooksLikeDateDigits(s);

    // "20261206" is a valid number but really a date; don't call it an amount.
    private static bool LooksLikeDateDigits(string s) => s.Trim().Length == 8 && s.Trim().All(char.IsDigit);

    // ---------------------------------------------------------------- parsing values

    public static bool TryParseDate(string text, string format, out DateTime date) =>
        DateTime.TryParseExact(text.Trim(), format, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    /// <summary>
    /// Reads an amount like "-1.234,56", "1,234.56", "€ 12,50", "(45.00)" or "12.50-".
    /// We strip currency symbols and spaces, work out the sign, remove the thousands separator,
    /// make the decimal mark a dot, and then parse with the invariant culture so the result never
    /// depends on the language settings of the server.
    /// </summary>
    public static bool TryParseAmount(string text, DecimalStyle style, out decimal amount)
    {
        amount = 0;
        var s = new string(text.Where(c => char.IsDigit(c) || c is ',' or '.' or '-' or '+' or '(' or ')').ToArray());
        if (s.Length == 0 || !s.Any(char.IsDigit)) return false;

        bool negative = false;
        if (s.StartsWith('(') && s.EndsWith(')')) { negative = true; s = s[1..^1]; } // accounting style
        if (s.EndsWith('-')) { negative = true; s = s[..^1]; }                      // some banks put the minus last
        if (s.StartsWith('-')) { negative = true; s = s[1..]; }
        else if (s.StartsWith('+')) s = s[1..];
        if (s.Any(c => c is '-' or '+' or '(' or ')')) return false;

        char thousands = style == DecimalStyle.Comma ? '.' : ',';
        char decimalMark = style == DecimalStyle.Comma ? ',' : '.';
        s = s.Replace(thousands.ToString(), "").Replace(decimalMark, '.');
        if (s.Count(c => c == '.') > 1) return false;

        if (!decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount)) return false;
        if (negative) amount = -amount;
        return true;
    }

    /// <summary>True if a direction cell means money out ("Af", "Debit", "D", "DR", "-", "Soll", ...).</summary>
    public static bool IsOutgoing(string direction)
    {
        var d = direction.Trim().ToLowerInvariant();
        return d is "af" or "debit" or "d" or "dr" or "-" or "out" or "uit" or "s" or "soll" or "withdrawal" or "debet";
    }

    /// <summary>
    /// Reads every data row with the given settings. Rows that can't be read are kept, with an
    /// Error, so the preview can show the user exactly which lines were skipped and why.
    /// </summary>
    public static List<CsvTransaction> Parse(string text, CsvSettings s)
    {
        var rows = ReadRows(text, s.Delimiter);
        var result = new List<CsvTransaction>();
        for (int i = s.HasHeader ? 1 : 0; i < rows.Count; i++)
        {
            var r = rows[i];
            string Cell(int col) => col >= 0 && col < r.Length ? r[col] : "";
            int rowNumber = i + 1;

            string name = Cell(s.NameColumn);
            string description = s.DescriptionColumn == s.NameColumn ? "" : Cell(s.DescriptionColumn);
            if (name.Length == 0) (name, description) = (description, "");

            DateTime? date = null;
            if (TryParseDate(Cell(s.DateColumn), s.DateFormat, out var d)) date = d;

            decimal? amount = ReadAmount(Cell, s, out var amountError);

            string? error = date == null ? $"Date \"{Cell(s.DateColumn)}\" doesn't match {s.DateFormat}."
                : amountError
                ?? (name.Length == 0 ? "No name or description." : null);

            result.Add(new CsvTransaction(rowNumber, date, name, description, amount, error));
        }
        return result;
    }

    private static decimal? ReadAmount(Func<int, string> cell, CsvSettings s, out string? error)
    {
        error = null;
        switch (s.SignMode)
        {
            case SignMode.DebitCredit:
            {
                // Usually only one of the two is filled in. Both are written as positive numbers.
                string debit = cell(s.DebitColumn), credit = cell(s.CreditColumn);
                decimal value = 0;
                bool any = false;
                if (debit.Length > 0)
                {
                    if (!TryParseAmount(debit, s.DecimalStyle, out var dv)) { error = $"Amount \"{debit}\" is not a number."; return null; }
                    value -= Math.Abs(dv); any = true;
                }
                if (credit.Length > 0)
                {
                    if (!TryParseAmount(credit, s.DecimalStyle, out var cv)) { error = $"Amount \"{credit}\" is not a number."; return null; }
                    value += Math.Abs(cv); any = true;
                }
                if (!any) { error = "No amount."; return null; }
                return value;
            }
            default:
            {
                string raw = cell(s.AmountColumn);
                if (!TryParseAmount(raw, s.DecimalStyle, out var value))
                {
                    error = raw.Length == 0 ? "No amount." : $"Amount \"{raw}\" is not a number.";
                    return null;
                }
                if (s.SignMode == SignMode.AmountWithDirection)
                    value = IsOutgoing(cell(s.DirectionColumn)) ? -Math.Abs(value) : Math.Abs(value);
                return value;
            }
        }
    }
}

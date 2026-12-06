using FinanceApp.Data;
using FinanceApp.Models;
using FinanceApp.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace FinanceApp.Pages.Statements;

// Import a bank CSV into one account, in three steps on one page:
//   1. Upload   (OnPostUploadAsync)  read the file and guess how it is laid out.
//   2. Preview  (OnPostPreviewAsync) the user fixes any guess and sees every row as it will be saved.
//   3. Save     (OnPostSaveAsync)    the ticked rows become one-time statements.
//
// Where does the file live between steps? Web requests are stateless: the server forgets
// everything after each response. Rather than storing the upload on disk or in a session, the
// page puts the CSV text in a hidden form field, so every Preview or Save post sends it back.
// That keeps the server simple and means nothing is left behind if the user walks away.
// (It's fine for a few MB; for huge files you would store them server-side instead.)
public class ImportModel : CustomerPageModel
{
    private readonly AppDbContext _db;
    public ImportModel(AppDbContext db) => _db = db;

    [BindProperty(SupportsGet = true)]
    public int AccountId { get; set; }

    [BindProperty] public IFormFile? Upload { get; set; }

    // ---- state carried between steps in hidden fields / form inputs ----
    [BindProperty] public string CsvText { get; set; } = "";
    [BindProperty] public string FileName { get; set; } = "";
    [BindProperty] public string Delimiter { get; set; } = "semicolon";
    [BindProperty] public bool HasHeader { get; set; }
    [BindProperty] public string DateFormat { get; set; } = "";
    [BindProperty] public DecimalStyle DecimalStyle { get; set; }
    [BindProperty] public SignMode SignMode { get; set; }
    [BindProperty] public int DateColumn { get; set; } = -1;
    [BindProperty] public int NameColumn { get; set; } = -1;
    [BindProperty] public int DescriptionColumn { get; set; } = -1;
    [BindProperty] public int AmountColumn { get; set; } = -1;
    [BindProperty] public int DebitColumn { get; set; } = -1;
    [BindProperty] public int CreditColumn { get; set; } = -1;
    [BindProperty] public int DirectionColumn { get; set; } = -1;

    /// <summary>The user's choice per preview row. Index i matches Transactions[i].</summary>
    [BindProperty] public List<RowChoice> Rows { get; set; } = new();

    public class RowChoice
    {
        public bool Include { get; set; }
        public string Type { get; set; } = "";
    }

    // ---- data for the view ----
    public Account? Account { get; set; }
    public List<Account> AccountChoices { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public List<CsvTransaction> Transactions { get; set; } = new();
    public HashSet<int> AlreadyImported { get; set; } = new();
    public List<string[]> SampleRows { get; set; } = new();
    public List<SelectListItem> ColumnOptions { get; set; } = new();
    public bool ShowPreview => CsvText.Length > 0;

    public SelectList TypeOptions => new(Enum.GetNames<StatementKind>());

    public static readonly Dictionary<string, char> DelimiterNames = new()
    {
        ["semicolon"] = ';', ["comma"] = ',', ["tab"] = '\t', ["pipe"] = '|'
    };

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await LoadAccountAsync()) return RedirectToPage("/Accounts/Index");
        return Page();
    }

    // Step 1: read the upload and guess the layout.
    public async Task<IActionResult> OnPostUploadAsync()
    {
        if (!await LoadAccountAsync()) return RedirectToPage("/Accounts/Index");

        if (Upload == null || Upload.Length == 0)
        {
            ModelState.AddModelError(nameof(Upload), "Choose a CSV file to upload.");
            return Page();
        }
        if (Upload.Length > CsvImport.MaxBytes)
        {
            ModelState.AddModelError(nameof(Upload), "That file is larger than 2 MB. Export a shorter date range.");
            return Page();
        }

        using var stream = new MemoryStream();
        await Upload.CopyToAsync(stream);
        CsvText = CsvImport.DecodeText(stream.ToArray());
        FileName = Path.GetFileName(Upload.FileName);

        var detection = CsvImport.Detect(CsvText);
        Warnings.AddRange(detection.Warnings);
        CopyFrom(detection.Settings);

        await BuildPreviewAsync(resetChoices: true);
        return Page();
    }

    // Step 2: the user changed a setting; show the preview again with fresh choices.
    public async Task<IActionResult> OnPostPreviewAsync()
    {
        if (!await LoadAccountAsync()) return RedirectToPage("/Accounts/Index");
        await BuildPreviewAsync(resetChoices: true);
        return Page();
    }

    // Step 3: save the ticked rows.
    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (!await LoadAccountAsync()) return RedirectToPage("/Accounts/Index");

        // Parse again from the hidden CSV text rather than trusting row data posted by the browser:
        // the only things we take from the form are the settings and the per-row tick + type.
        Transactions = CsvImport.Parse(CsvText, ToSettings());
        var validTypes = Enum.GetNames<StatementKind>();
        int saved = 0;

        for (int i = 0; i < Transactions.Count && i < Rows.Count; i++)
        {
            var t = Transactions[i];
            var choice = Rows[i];
            if (!choice.Include || !t.IsValid) continue;

            var type = validTypes.Contains(choice.Type) ? choice.Type : DefaultType(t);
            _db.Statements.Add(new Statement
            {
                StatementType = type,
                Name = Truncate(t.Name, 100),
                Description = Truncate(t.Description, 250),
                // Statements store a positive amount; the type (Income or not) says which way it goes.
                Balance = Math.Abs(t.Amount!.Value),
                OneTime = true,
                Frequency = "Once",
                StartDate = t.Date!.Value.Date,
                AccountId = AccountId,
                CustomerId = CustomerId
            });
            saved++;
        }

        // SaveChangesAsync writes all the new rows in one database transaction: all or nothing.
        await _db.SaveChangesAsync();
        TempData["ImportMessage"] = saved == 1
            ? $"Imported 1 statement into {Account!.Name}."
            : $"Imported {saved} statements into {Account!.Name}.";
        return RedirectToPage("/Statements/Index", new { accountId = AccountId });
    }

    // ------------------------------------------------------------------ helpers

    private async Task BuildPreviewAsync(bool resetChoices)
    {
        var settings = ToSettings();
        var allRows = CsvImport.ReadRows(CsvText, settings.Delimiter);
        var header = settings.HasHeader && allRows.Count > 0 ? allRows[0] : null;
        SampleRows = allRows.Skip(settings.HasHeader ? 1 : 0).Take(3).ToList();

        // Column dropdown: "1. Datum" when there is a header, otherwise "Column 1 (e.g. 20261201)".
        int columns = allRows.Count == 0 ? 0 : allRows.Max(r => r.Length);
        ColumnOptions = new() { new SelectListItem("(none)", "-1") };
        for (int c = 0; c < columns; c++)
        {
            string example = SampleRows.FirstOrDefault(r => c < r.Length && r[c].Length > 0)?[c] ?? "";
            if (example.Length > 25) example = example[..25] + "…";
            string label = header != null && c < header.Length && header[c].Length > 0
                ? $"{c + 1}. {header[c]}"
                : $"Column {c + 1}";
            if (example.Length > 0) label += $" (e.g. {example})";
            ColumnOptions.Add(new SelectListItem(label, c.ToString()));
        }

        Transactions = CsvImport.Parse(CsvText, settings);
        if (Transactions.Count > 0 && Transactions.All(t => !t.IsValid))
            Warnings.Add("No rows could be read with these settings. Check the columns and formats below.");

        // Duplicate check: a row counts as already imported when this account has a one-time
        // statement with the same date, amount, direction and name. Those rows start unticked,
        // so importing an overlapping export twice doesn't double your history.
        var existing = await _db.Statements
            .Where(s => s.CustomerId == CustomerId && s.AccountId == AccountId && s.OneTime)
            .Select(s => new { s.StartDate, s.Balance, s.StatementType, s.Name })
            .ToListAsync();
        var keys = existing
            .Select(s => DuplicateKey(s.StartDate, s.Balance, s.StatementType == nameof(StatementKind.Income), s.Name))
            .ToHashSet();
        AlreadyImported = Transactions
            .Select((t, i) => (t, i))
            .Where(x => x.t.IsValid && keys.Contains(DuplicateKey(x.t.Date, Math.Abs(x.t.Amount!.Value), x.t.Amount > 0, Truncate(x.t.Name, 100))))
            .Select(x => x.i)
            .ToHashSet();

        if (resetChoices)
        {
            // Model binding already filled Rows from the old form; ModelState would otherwise make
            // the inputs show the old values, so clear it before handing out fresh defaults.
            ModelState.Clear();
            Rows = Transactions.Select((t, i) => new RowChoice
            {
                Include = t.IsValid && !AlreadyImported.Contains(i),
                Type = t.IsValid ? DefaultType(t) : ""
            }).ToList();
        }
    }

    private static string DuplicateKey(DateTime? date, decimal amount, bool income, string name) =>
        $"{date:yyyy-MM-dd}|{amount:0.00}|{income}|{name.Trim().ToLowerInvariant()}";

    // Money in becomes Income; money out starts as Other and can be changed per row.
    private static string DefaultType(CsvTransaction t) =>
        t.Amount > 0 ? nameof(StatementKind.Income) : nameof(StatementKind.Other);

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    private CsvSettings ToSettings() => new()
    {
        Delimiter = DelimiterNames.GetValueOrDefault(Delimiter, ';'),
        HasHeader = HasHeader,
        DateFormat = string.IsNullOrEmpty(DateFormat) ? CsvImport.DateFormats[0] : DateFormat,
        DecimalStyle = DecimalStyle,
        SignMode = SignMode,
        DateColumn = DateColumn,
        NameColumn = NameColumn,
        DescriptionColumn = DescriptionColumn,
        AmountColumn = AmountColumn,
        DebitColumn = DebitColumn,
        CreditColumn = CreditColumn,
        DirectionColumn = DirectionColumn
    };

    private void CopyFrom(CsvSettings s)
    {
        Delimiter = DelimiterNames.First(kv => kv.Value == s.Delimiter).Key;
        HasHeader = s.HasHeader;
        DateFormat = s.DateFormat;
        DecimalStyle = s.DecimalStyle;
        SignMode = s.SignMode;
        DateColumn = s.DateColumn;
        NameColumn = s.NameColumn;
        DescriptionColumn = s.DescriptionColumn;
        AmountColumn = s.AmountColumn;
        DebitColumn = s.DebitColumn;
        CreditColumn = s.CreditColumn;
        DirectionColumn = s.DirectionColumn;
    }

    // Loads the chosen account, checking it belongs to the signed-in customer.
    private async Task<bool> LoadAccountAsync()
    {
        AccountChoices = await _db.Accounts
            .Where(a => a.CustomerId == CustomerId)
            .OrderBy(a => a.Name)
            .ToListAsync();
        if (AccountId == 0) AccountId = AccountChoices.FirstOrDefault()?.Id ?? 0;
        Account = AccountChoices.FirstOrDefault(a => a.Id == AccountId);
        return Account != null;
    }
}

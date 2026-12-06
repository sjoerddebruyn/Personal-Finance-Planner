namespace FinanceApp.Pages;

/// <summary>
/// The text at the top of a page: its title, one sentence on what the page is for,
/// and (optionally) a few numbered steps on how to use it.
/// Pages pass one of these to the _PageIntro partial, so every page explains itself the same way.
/// </summary>
/// <param name="Title">The page heading.</param>
/// <param name="Lead">One or two sentences: what this page is for.</param>
/// <param name="Steps">How to use the page, one short step each. Leave empty for no steps.</param>
public record PageIntro(string Title, string Lead, params string[] Steps);

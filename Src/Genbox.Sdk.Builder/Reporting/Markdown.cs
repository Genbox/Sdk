namespace Genbox.Sdk.Builder.Reporting;

internal static class Markdown
{
    // Escape table cells and paragraphs while keeping quotes readable in the terminal.
    public static string Cell(string value) => value
                                               .Replace("&", "&amp;", StringComparison.Ordinal)
                                               .Replace("<", "&lt;", StringComparison.Ordinal)
                                               .Replace(">", "&gt;", StringComparison.Ordinal)
                                               .Replace("|", "&#124;", StringComparison.Ordinal)
                                               .Replace("\r", "", StringComparison.Ordinal)
                                               .Replace("\n", "<br>", StringComparison.Ordinal);
}
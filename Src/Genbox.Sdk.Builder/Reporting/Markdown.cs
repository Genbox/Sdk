namespace Genbox.Sdk.Builder.Reporting;

internal static class Markdown
{
    // A column name that ends with a colon is right-aligned. Table escapes the cells.
    public static string Table(string heading, string[] columns, IEnumerable<string[]> rows) => string.Join('\n',
    [
        heading, "",
        Row(columns.Select(column => column.TrimEnd(':'))),
        Row(columns.Select(column => column.EndsWith(':') ? "---:" : "---")),
        .. rows.Select(row => Row(row.Select(Cell)))
    ]);

    // Escape table cells and paragraphs while keeping quotes readable in the terminal.
    public static string Cell(string value) => value
                                               .Replace("&", "&amp;", StringComparison.Ordinal)
                                               .Replace("<", "&lt;", StringComparison.Ordinal)
                                               .Replace(">", "&gt;", StringComparison.Ordinal)
                                               .Replace("|", "&#124;", StringComparison.Ordinal)
                                               .Replace("\r", "", StringComparison.Ordinal)
                                               .Replace("\n", "<br>", StringComparison.Ordinal);

    private static string Row(IEnumerable<string> cells) => $"| {string.Join(" | ", cells)} |";
}
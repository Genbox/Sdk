using System.Globalization;

namespace Genbox.Sdk.Builder.Reporting;

internal sealed class PowerShellModuleReport
{
    private readonly List<string> _lines =
    [
        "## PowerShell modules",
        "",
        "| Module | Version | Prerelease | Lib files | Package bytes | Checks | Publishable |",
        "| --- | --- | --- | ---: | ---: | --- | --- |"
    ];

    // The publish action skips prereleases, so a prerelease module is never published.
    public void Add(PowerShellModuleResult module)
    {
        string prerelease = module.Prerelease ?? "—";
        string publishable = module.Prerelease == null ? "Yes" : "No (prerelease)";
        _lines.Add(string.Create(CultureInfo.InvariantCulture, $"| {Markdown.Cell(module.Name)} | {Markdown.Cell(module.Version)} | {Markdown.Cell(prerelease)} | {module.LibraryFiles} | {module.PackageBytes} | {Markdown.Cell(string.Join(", ", module.Checks))} | {publishable} |"));
    }

    public string Render() => string.Join('\n', _lines);
}
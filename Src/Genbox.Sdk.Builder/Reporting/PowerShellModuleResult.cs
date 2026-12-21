using System.Globalization;

namespace Genbox.Sdk.Builder.Reporting;

internal sealed record PowerShellModuleResult(string Name, string Version, string? Prerelease, int LibraryFiles, long PackageBytes, IReadOnlyList<string> Checks)
{
    // The publish action skips prereleases, so a prerelease module is never published.
    public static string Render(IEnumerable<PowerShellModuleResult> modules) => Markdown.Table("## PowerShell modules",
        ["Module", "Version", "Prerelease", "Lib files:", "Package bytes:", "Checks", "Publishable"],
        modules.Select(module => (string[])
        [
            module.Name, module.Version, module.Prerelease ?? "—", module.LibraryFiles.ToString(CultureInfo.InvariantCulture), module.PackageBytes.ToString(CultureInfo.InvariantCulture),
            string.Join(", ", module.Checks), module.Prerelease == null ? "Yes" : "No (prerelease)"
        ]));
}
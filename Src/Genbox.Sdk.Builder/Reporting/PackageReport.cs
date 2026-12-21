using System.Globalization;
using Genbox.Sdk.Builder.Packaging;

namespace Genbox.Sdk.Builder.Reporting;

internal sealed class PackageReport
{
    private readonly List<string[]> _rows = [];

    // The rules are those release validation ran, or none outside release validation.
    public void Add(PackageMetadata metadata, long packageBytes, long? symbolBytes, string? validation) => _rows.Add(
    [
        metadata.Id, metadata.Version.ToFullString(), metadata.Targets, packageBytes.ToString(CultureInfo.InvariantCulture),
        symbolBytes?.ToString(CultureInfo.InvariantCulture) ?? "—", validation ?? "—"
    ]);

    public string Render() => Markdown.Table("## NuGet packages", ["Package", "Version", "Targets", "Package bytes:", "Symbol bytes:", "Validation rules"], _rows);
}
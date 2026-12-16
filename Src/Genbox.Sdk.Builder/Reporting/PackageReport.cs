using System.Globalization;
using Genbox.Sdk.Builder.Packaging;

namespace Genbox.Sdk.Builder.Reporting;

internal sealed class PackageReport
{
    private readonly List<string> _lines =
    [
        "## NuGet packages",
        "",
        "| Package | Version | Targets | Package bytes | Symbol bytes | Validation rules |",
        "| --- | --- | --- | ---: | ---: | --- |"
    ];

    // The rules are those release validation ran, or none outside release validation.
    public void Add(PackageMetadata metadata, long packageBytes, long? symbolBytes, string? validation)
    {
        string symbolSize = symbolBytes?.ToString(CultureInfo.InvariantCulture) ?? "—";
        _lines.Add(string.Create(CultureInfo.InvariantCulture, $"| {Markdown.Cell(metadata.Id)} | {Markdown.Cell(metadata.Version.ToFullString())} | {Markdown.Cell(metadata.Targets)} | {packageBytes} | {symbolSize} | {Markdown.Cell(validation ?? "—")} |"));
    }

    public string Render() => string.Join('\n', _lines);
}
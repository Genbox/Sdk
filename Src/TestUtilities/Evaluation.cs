namespace Genbox.Sdk.Roles.Tests;

internal sealed record Evaluation
{
    public int ExitCode { get; init; }
    public string Output { get; init; } = "";
    public IReadOnlyDictionary<string, string> Properties { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string>>> Items { get; init; } = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string>>>(StringComparer.Ordinal);

    public string this[string property] => Properties[property];

    public IEnumerable<string> Identities(string item) => Items[item].Select(metadata => metadata["Identity"]);
}
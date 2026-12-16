using System.Text.RegularExpressions;

namespace Genbox.Sdk.Roles.Tests;

internal sealed partial class GlobalConfig(string name, string role)
{
    public string Name { get; } = name;
    public string Role { get; } = role;
    public Dictionary<string, Setting> Settings { get; } = new Dictionary<string, Setting>(StringComparer.OrdinalIgnoreCase);
    public List<string> Errors { get; } = [];
    public List<(string Id, string Owner)> Coverage { get; } = [];

    // For example "# Covered by CA1307, CA1309, and CA1310 for strings".
    [GeneratedRegex(@"\A# Covered by (?<owner>[A-Z]+[0-9]+)(?:(?:, and |, | and )(?<owner>[A-Z]+[0-9]+))*", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex CoverageRegex { get; }

    public void Report(int line, string message) => Errors.Add($"{Name}({line}): {message}");

    public static GlobalConfig Parse(string name, string role, string[] lines)
    {
        GlobalConfig config = new GlobalConfig(name, role);
        string[] owners = [];

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();

            if (line.StartsWith("# Covered by ", StringComparison.Ordinal))
            {
                owners = CoverageRegex.Match(line).Groups["owner"].Captures.Select(capture => capture.Value).ToArray();
                if (owners.Length == 0)
                    config.Report(i + 1, "Expected a rule ID after 'Covered by'.");
            }

            if (line.Length == 0 || line[0] == '#')
                continue;

            if (line.Split('=', 2, StringSplitOptions.TrimEntries) is not [var key, var value])
            {
                config.Report(i + 1, $"Invalid setting '{line}'.");
                continue;
            }

            if (!config.Settings.TryAdd(key, new Setting(i + 1, value)))
                config.Report(i + 1, $"Duplicate '{key}' first set on line {config.Settings[key].Line}.");

            if (GetDiagnosticId(key) is {} id)
                config.Coverage.AddRange(owners.Select(owner => (id, owner)));

            owners = [];
        }

        return config;
    }

    public static string? GetDiagnosticId(string key)
    {
        const string prefix = "dotnet_diagnostic.";
        const string suffix = ".severity";
        return key.Length > prefix.Length + suffix.Length && key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && key.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            ? key[prefix.Length..^suffix.Length]
            : null;
    }

    public Setting? Find(string id) => Settings.GetValueOrDefault($"dotnet_diagnostic.{id}.severity");
    internal sealed record Setting(int Line, string Value);
}
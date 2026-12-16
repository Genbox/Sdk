using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Genbox.Sdk.Roles.Tests;

internal sealed class DiagnosticCatalog : IAnalyzerAssemblyLoader
{
    // Missing providers should produce one actionable error, even if hundreds of rules depend on them.
    private static readonly string[] RequiredProviders =
    [
        "Microsoft.CodeAnalysis.CSharp", "Microsoft.CodeAnalysis.CSharp.CodeStyle", "Microsoft.CodeAnalysis.CodeStyle",
        "Microsoft.CodeAnalysis.NetAnalyzers", "Microsoft.CodeAnalysis.CSharp.NetAnalyzers",
        "Microsoft.CodeAnalysis.CSharp.BannedApiAnalyzers", "Microsoft.CodeAnalysis.PublicApiAnalyzers",
        "Microsoft.VisualStudio.Threading.Analyzers", "Microsoft.VisualStudio.Threading.Analyzers.CSharp",
        "IDisposableAnalyzers", "Meziantou.Analyzer", "Roslynator.CSharp.Analyzers", "SharpSource", "SonarAnalyzer.CSharp", "xunit.analyzers"
    ];

    private readonly Dictionary<string, DiagnosticRule> _rules = new Dictionary<string, DiagnosticRule>(StringComparer.OrdinalIgnoreCase);

    public DiagnosticCatalog()
    {
        string[] paths = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "AnalyzerPaths.txt"));
        Dictionary<string, bool> defaults = ReadSdkDefaults(paths);
        List<string> failures = new List<string>();
        HashSet<string> missing = new HashSet<string>(RequiredProviders, StringComparer.OrdinalIgnoreCase);

        foreach (string path in paths.Where(p => p.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
        {
            string provider = Path.GetFileNameWithoutExtension(path);
            missing.Remove(provider);
            string? role = provider switch
            {
                "xunit.analyzers" => "Genbox.Sdk.Test",
                "Microsoft.CodeAnalysis.PublicApiAnalyzers" => "Genbox.Sdk.Library",
                _ => null
            };

            AnalyzerFileReference reference = new AnalyzerFileReference(path, this);
            reference.AnalyzerLoadFailed += (_, args) => failures.Add($"{path}: {args.Message}");

            foreach (DiagnosticAnalyzer analyzer in reference.GetAnalyzers(LanguageNames.CSharp))
            {
                foreach (DiagnosticDescriptor rule in analyzer.SupportedDiagnostics)
                    _rules.TryAdd(rule.Id, new DiagnosticRule(rule, role, defaults.GetValueOrDefault(rule.Id, rule.IsEnabledByDefault)));
            }
        }

        foreach (string provider in missing)
            failures.Add($"Analyzer unavailable: {provider}. Check the project's analyzer references and build settings.");

        if (failures.Count > 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
    }

    // Analyzer dependencies are beside their assemblies in the restored packages.
    Assembly IAnalyzerAssemblyLoader.LoadFromPath(string fullPath) => Assembly.LoadFrom(fullPath);
    void IAnalyzerAssemblyLoader.AddDependencyLocation(string fullPath) {}

    public DiagnosticRule? Find(string id) => _rules.GetValueOrDefault(id);

    public HashSet<string> EnabledDiagnostics(GlobalConfig config, GlobalConfig? shared)
    {
        HashSet<string> enabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach ((string id, DiagnosticRule rule) in _rules)
        {
            string? severity = (config.Find(id) ?? shared?.Find(id))?.Value;
            if (rule.AppliesTo(config.Role) && (severity is null or "default" ? rule.EnabledByDefault : severity != "none"))
                enabled.Add(id);
        }

        return enabled;
    }

    // AnalysisMode=All enables SDK rules whose descriptor alone says they are disabled.
    private static Dictionary<string, bool> ReadSdkDefaults(string[] paths)
    {
        Dictionary<string, bool> defaults = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        foreach (string path in paths.Where(p => p.EndsWith(".globalconfig", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (string line in File.ReadLines(path))
            {
                if (line.Split('=', 2, StringSplitOptions.TrimEntries) is [var key, var value] && GlobalConfig.GetDiagnosticId(key) is {} id)
                    defaults[id] = value != "none";
            }
        }

        return defaults;
    }
}
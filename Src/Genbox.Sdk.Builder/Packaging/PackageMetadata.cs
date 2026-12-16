using System.Text.RegularExpressions;
using Genbox.Sdk.Builder.Infrastructure;
using NuGet.Packaging;
using NuGet.Packaging.Core;
using NuGet.Versioning;

namespace Genbox.Sdk.Builder.Packaging;

internal sealed partial record PackageMetadata(string Id, NuGetVersion Version, string Targets)
{
    public IReadOnlyList<PackageDependency> Dependencies { get; private init; } = [];

    // "Package Description" is what the .NET SDK writes when a project sets none. A longer name or tag that starts with one of these words is fine.
    [GeneratedRegex(@"\A[\s;,]*(?:\z|(?:Genbox\.)?(?:TODO|TBD|FIXME)(?![.-]?\w)|(?:Genbox\.)?(?:ReplaceMe|ChangeMe|Placeholder|Package\s+Description)\.?\s*\z)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Patterns.TimeoutMilliseconds)]
    private static partial Regex PlaceholderRegex { get; }

    public static bool IsValidId(string id) => id.Length <= PackageIdValidator.MaxPackageIdLength && PackageIdValidator.IsValidPackageId(id);

    public static PackageMetadata Read(string package, bool release, string expectedVersion)
    {
        using PackageArchiveReader archive = new PackageArchiveReader(package);
        string[] files = archive.GetFiles().ToArray();

        try
        {
            NuspecReader manifest = archive.NuspecReader;
            string id = manifest.GetId();
            if (!IsValidId(id))
                throw new InvalidOperationException($"{package}: invalid package ID '{id}'.");

            if (release)
            {
                RejectPlaceholder(package, "package ID", id);
                RejectPlaceholder(package, "package description", manifest.GetDescription());
                RejectPlaceholder(package, "package tags", manifest.GetTags());
            }

            NuGetVersion version = manifest.GetVersion();
            if (expectedVersion.Length > 0 && version.OriginalVersion != expectedVersion)
                throw new InvalidOperationException($"{package}: version {version} does not match expected {expectedVersion}.");

            return new PackageMetadata(id, version, ReadTargets(files, package))
            {
                Dependencies = manifest.GetDependencyGroups(useStrictVersionCheck: true).SelectMany(group => group.Packages).ToArray()
            };
        }
        catch (Exception error) when (error is PackagingException or ArgumentException or FormatException)
        {
            throw new InvalidOperationException($"{package}: invalid .nuspec: {error.Message}", error);
        }
    }

    private static void RejectPlaceholder(string package, string field, string value)
    {
        if (PlaceholderRegex.IsMatch(value))
            throw new InvalidOperationException($"{package}: replace the placeholder {field}.");
    }

    private static string ReadTargets(string[] files, string package)
    {
        HashSet<string> targets = new HashSet<string>(StringComparer.Ordinal);

        foreach (string file in files)
        {
            if (file.Split('/') is ["lib" or "ref" or "tools", var framework, _, ..])
                targets.Add(framework);

            if (!file.StartsWith("analyzers/", StringComparison.OrdinalIgnoreCase) || !file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                continue;

            string name = Path.GetFileName(file);
            if (name.Equals("Microsoft.CodeAnalysis.dll", StringComparison.OrdinalIgnoreCase) || name.Equals("Microsoft.CodeAnalysis.CSharp.dll", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"{package}: remove {file}. The compiler supplies Roslyn to the analyzer.");

            targets.Add(file.Contains("/cs/", StringComparison.OrdinalIgnoreCase) ? "C# analyzer" : "Analyzer");
        }

        return string.Join(", ", targets);
    }
}
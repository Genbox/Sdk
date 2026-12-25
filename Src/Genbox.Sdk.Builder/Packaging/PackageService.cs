using System.Text.Json;
using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Reporting;
using NuGet.Packaging.Core;
using static Genbox.Sdk.Builder.Infrastructure.BuildFiles;

namespace Genbox.Sdk.Builder.Packaging;

// Validate the complete set before exposing it to the publish job.
internal sealed class PackageService(BuildSession run)
{
    public IReadOnlyList<PackageMetadata> Stage(string staging, string work)
    {
        foreach (ResolvedAction<Solution> solution in run.Plan.PackageSolutions)
            run.DotNet.Pack(solution.Path, Directory.CreateDirectory(Path.Combine(work, solution.Id)).FullName);

        return Collect(staging, work);
    }

    internal IReadOnlyList<PackageMetadata> Collect(string staging, string work)
    {
        Directory.CreateDirectory(staging);
        Dictionary<string, string> owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        List<StagedPackage> packages = [];

        foreach (ResolvedAction<Solution> solution in run.Plan.PackageSolutions)
        {
            foreach (StagedPackage package in ReadPackages(new DirectoryInfo(Path.Combine(work, solution.Id)), owners, solution))
            {
                package.File.MoveTo(Path.Combine(staging, package.File.Name));
                if (package.Symbols is {} symbols)
                    symbols.MoveTo(Path.Combine(staging, symbols.Name));

                packages.Add(package);
            }
        }

        return Validate(packages);
    }

    private IEnumerable<StagedPackage> ReadPackages(DirectoryInfo input, Dictionary<string, string> owners, ResolvedAction<Solution> solution)
    {
        Dictionary<string, (FileInfo? Package, FileInfo? Symbols)> pairs = new Dictionary<string, (FileInfo?, FileInfo?)>(PathComparer);

        foreach (FileInfo file in input.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            bool symbols = file.Extension.Equals(".snupkg", StringComparison.OrdinalIgnoreCase);
            if (!symbols && !file.Extension.Equals(".nupkg", StringComparison.OrdinalIgnoreCase))
                continue;

            if (file.Name.EndsWith(".symbols.nupkg", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"{file.FullName}: legacy symbol packages are unsupported. Set SymbolPackageFormat=snupkg.");

            if (PathComparer.Equals(file.DirectoryName, input.FullName))
                throw new InvalidOperationException($"{solution.Path}: solution pack did not isolate project outputs. Use a current Genbox.Sdk role for each packable project.");

            if (!owners.TryAdd(file.Name, file.FullName))
                throw new InvalidOperationException($"{solution.Path}: duplicate package output '{file.Name}' from {owners[file.Name]} and {file.FullName}. Give each project its own PackageId.");

            // Symbols must come from the same project directory as the package.
            string key = Path.ChangeExtension(file.FullName, null);
            (FileInfo? Package, FileInfo? Symbols) pair = pairs.GetValueOrDefault(key);
            pairs[key] = symbols ? (pair.Package, file) : (file, pair.Symbols);
        }

        if (pairs.Count == 0)
            throw new InvalidOperationException($"No packages produced for {solution.Path}.");

        foreach ((FileInfo? file, FileInfo? symbols) in pairs.Values)
        {
            if (file == null)
                throw new InvalidOperationException($"No matching NuGet package for {symbols!.FullName}.");

            PackageMetadata metadata = PackageMetadata.Read(file.FullName, run.ReleaseValidation, run.Options.ExpectedVersion);
            if (!run.Plan.Packages.TryGetValue(metadata.Id, out PackageDeclaration? declaration) || solution != declaration.Solution)
                throw new InvalidOperationException($"Unexpected package '{metadata.Id}'. Check the packages passed to the Solution in Build.cs.");

            if (declaration.Package.Validation.RequiresSymbols && symbols == null)
                throw new InvalidOperationException($"Missing matching symbol package: {Path.ChangeExtension(file.FullName, ".snupkg")}");

            yield return new StagedPackage(file, symbols, metadata, ReadAssetsPath(file), declaration.Package.Validation);
        }
    }

    private PackageMetadata[] Validate(IEnumerable<StagedPackage> inputs)
    {
        Dictionary<string, StagedPackage> packages = new Dictionary<string, StagedPackage>(StringComparer.OrdinalIgnoreCase);

        foreach (StagedPackage package in inputs.OrderBy(package => package.File.Name, StringComparer.Ordinal))
        {
            if (!packages.TryAdd(package.Metadata.Id, package))
                throw new InvalidOperationException($"Duplicate package ID '{package.Metadata.Id}'.");
        }

        foreach (StagedPackage package in packages.Values)
            CheckDependencies(package, packages);

        string[] missing = run.Plan.Packages.Keys.Where(id => !packages.ContainsKey(id)).ToArray();
        if (missing.Length > 0)
            throw new InvalidOperationException($"Missing expected packages: {string.Join(", ", missing)}.");

        if (run.ReleaseValidation)
        {
            string[] failures = packages.Values.SelectMany(package => package.Validation.Validate(package.File.FullName)).ToArray();
            if (failures.Length > 0)
                throw new InvalidOperationException("Package validation failed:" + string.Concat(failures.Select(failure => Environment.NewLine + "  " + failure)));
        }

        PackageReport report = new PackageReport();
        foreach (StagedPackage package in packages.Values)
            report.Add(package.Metadata, package.File.Length, package.Symbols?.Length, run.ReleaseValidation ? package.Validation.Description : null);

        run.Summary.AddReport(report.Render());
        return packages.Values.Select(package => package.Metadata).ToArray();
    }

    private static string ReadAssetsPath(FileInfo file)
    {
        string path = Path.Combine(file.DirectoryName!, "project.assets.path");
        string? assets = File.Exists(path) ? File.ReadAllText(path).TrimEnd('\r', '\n') : null;
        if (string.IsNullOrWhiteSpace(assets))
            throw new InvalidOperationException($"{file.Name}: missing project.assets.path. Use a current Genbox.Sdk role for each packable project.");

        return assets;
    }

    private static void CheckDependencies(StagedPackage package, Dictionary<string, StagedPackage> packages)
    {
        HashSet<string>? missing = null;

        foreach (PackageDependency dependency in package.Metadata.Dependencies)
        {
            if (packages.TryGetValue(dependency.Id, out StagedPackage? other))
            {
                if (!dependency.VersionRange.Satisfies(other.Metadata.Version))
                    throw new InvalidOperationException($"{package.Metadata.Id} requires {dependency.Id} {dependency.VersionRange}, but the staged version is {other.Metadata.Version}.");
            }
            else
            {
                missing ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                missing.Add(dependency.Id);
            }
        }

        if (missing == null)
            return;

        // The restore graph distinguishes an omitted project from an ordinary feed dependency.
        using FileStream stream = File.OpenRead(package.AssetsFile);
        using JsonDocument document = JsonDocument.Parse(stream);
        using JsonElement.ObjectEnumerator libraries = document.RootElement.GetProperty("libraries").EnumerateObject();

        foreach (JsonProperty library in libraries)
        {
            if (!library.Value.GetProperty("type").ValueEquals("project"))
                continue;

            string id = library.Name[..library.Name.LastIndexOf('/')];
            if (missing.Contains(id))
                throw new InvalidOperationException($"""{package.Metadata.Id} depends on project package '{id}', which was not produced. Pack that project, use a PackageReference for an independently published dependency, or set PrivateAssets="all" on a private reference.""");
        }
    }

    private sealed record StagedPackage(FileInfo File, FileInfo? Symbols, PackageMetadata Metadata, string AssetsFile, PackageValidation Validation);
}
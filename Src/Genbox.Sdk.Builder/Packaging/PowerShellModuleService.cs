using System.Globalization;
using System.Text;
using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Builder.Reporting;
using static Genbox.Sdk.Builder.Infrastructure.BuildFiles;

namespace Genbox.Sdk.Builder.Packaging;

// Keep modules separate from the NuGet feed even when they share a package ID.
internal sealed class PowerShellModuleService(BuildSession run)
{
    public const string Requirements = "PowerShell 7.5 or later, or 7.4 with PSResourceGet 1.1 or later";
    private const string Script = "PowerShellModule.ps1";

    public static string? CheckPowerShell(IProcessRunner process, string directory, string executable)
    {
        string found = process.Capture(executable, ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", Encoding.UTF8.GetString(Resource("PowerShellRequirements.ps1"))], directory);
        return found.Length == 0 ? null : $"pwsh is {found}. PowerShell modules need PSResourceGet 1.1 or later. Use PowerShell 7.5 or later, or run Install-PSResource Microsoft.PowerShell.PSResourceGet.";
    }

    public void Stage(string staging, string work, IReadOnlyList<PackageMetadata> packages)
    {
        Directory.CreateDirectory(work);
        string script = Path.Combine(work, Script);
        File.WriteAllBytes(script, Resource(Script));

        run.Summary.AddReport(PowerShellModuleResult.Render(run.Plan.Modules.Select(action => PackModule(action, staging, work, script, packages))));
    }

    private PowerShellModuleResult PackModule(ResolvedAction<PowerShellModule> action, string staging, string work, string script, IReadOnlyList<PackageMetadata> packages)
    {
        string name = action.Id;
        string source = Path.GetDirectoryName(action.Path)!;
        string target = Path.Combine(staging, "modules", name);
        ModuleFiles.Copy(action.Location, source, ModuleFiles.List(run, source), target);

        PublishedProject[] published = PublishProjects(action, Path.Combine(work, name));
        int libraries = ModuleFiles.MergeLibraries(published, Path.Combine(target, "lib"));
        string version = ModuleVersion.Check(action.Location, published, packages, run.Options.ExpectedVersion);
        (string moduleVersion, string? prerelease) = ModuleVersion.Split(version);
        string packageVersion = prerelease == null ? moduleVersion : moduleVersion + "-" + prerelease;

        // Each compression has its own destination, so another module cannot mask missing or extra files.
        string destination = Directory.CreateDirectory(Path.Combine(work, name, "package")).FullName;
        IReadOnlyList<string> checks = Compress(script, target, destination, moduleVersion, prerelease, action.Step.SmokeTestPath(run.Root));
        string package = CheckPackage(action.Location, destination, name, packageVersion, run.ReleaseValidation);
        long size = new FileInfo(package).Length;
        string feed = Directory.CreateDirectory(Path.Combine(staging, "packages")).FullName;
        File.Move(package, Path.Combine(feed, Path.GetFileName(package)));

        return new PowerShellModuleResult(name, packageVersion, prerelease, libraries, size, checks);
    }

    private PublishedProject[] PublishProjects(ResolvedAction<PowerShellModule> action, string work) => action.Step.ProjectPaths(run.Root).Select((project, index) =>
    {
        string output = Path.Combine(work, index.ToString(CultureInfo.InvariantCulture));
        (string targetFileName, string packageId) = run.DotNet.Publish(project, action.Step.Framework, output);
        return new PublishedProject(project, output, packageId, ModuleVersion.ReadInformationalVersion(Path.Combine(output, targetFileName)));
    }).ToArray();

    // Returns the checks that the script made.
    private List<string> Compress(string script, string module, string destination, string version, string? prerelease, string? smokeTest)
    {
        // Only paths and versions go on the command line, which Builder logs.
        List<string> arguments = ["-NoLogo", "-NoProfile", "-NonInteractive", "-File", script, "-Module", module, "-Version", version, "-Destination", destination];
        List<string> checks = ["manifest", "import", "exports"];
        if (prerelease != null)
            arguments.AddRange(["-Prerelease", prerelease]);

        if (smokeTest != null)
        {
            arguments.AddRange(["-SmokeTest", smokeTest]);
            checks.Add("smoke test");
        }

        if (run.ReleaseValidation)
        {
            arguments.Add("-Release");
            checks.Add("release metadata");
        }

        run.Process.Run(run.PowerShellPath, arguments, run.Root);
        return checks;
    }

    internal static string CheckPackage(string location, string destination, string name, string packageVersion, bool release)
    {
        string[] produced = Directory.GetFiles(destination).Order(StringComparer.Ordinal).ToArray();
        string expectedFile = $"{name}.{packageVersion}.nupkg";
        if (produced is not [var package] || !string.Equals(Path.GetFileName(package), expectedFile, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"{location}: expected Compress-PSResource to write {expectedFile}, but it wrote {(produced.Length == 0 ? "nothing" : string.Join(", ", produced.Select(Path.GetFileName)))}.");

        PackageMetadata metadata = PackageMetadata.Read(package, release, packageVersion);
        if (!string.Equals(metadata.Id, name, StringComparison.Ordinal))
            throw new InvalidOperationException($"{package}: expected the package ID '{name}', got '{metadata.Id}'.");

        return package;
    }
}
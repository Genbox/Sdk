using System.Globalization;
using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Builder.Reporting;
using static Genbox.Sdk.Builder.Infrastructure.BuildFiles;

namespace Genbox.Sdk.Builder.Packaging;

// Keep modules separate from the NuGet feed even when they share a package ID.
internal sealed class PowerShellModuleService(BuildSession run)
{
    internal const string Requirements = "PowerShell 7.5 or later, or 7.4 with PSResourceGet 1.1 or later";
    private const string Script = "PowerShellModule.ps1";

    // PowerShell 7.4 ships PSResourceGet 1.0, which has no Compress-PSResource. PowerShell 7.5 ships 1.1.
    private const string RequirementsProbe = """
                                             $ErrorActionPreference = 'Stop'
                                             $resourceGet = Get-Module -ListAvailable -Name Microsoft.PowerShell.PSResourceGet | Sort-Object Version -Descending | Select-Object -First 1
                                             if ($PSVersionTable.PSVersion -lt [version]'7.4' -or !$resourceGet -or $resourceGet.Version -lt [version]'1.1.0') {
                                                 Write-Output "PowerShell $($PSVersionTable.PSVersion) with PSResourceGet $(if ($resourceGet) { $resourceGet.Version } else { 'none' })"
                                             }
                                             """;

    public static string? CheckPowerShell(ProcessRunner process, string directory, string executable)
    {
        string found = process.Capture(executable, ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", RequirementsProbe], directory);
        return found.Length == 0 ? null : $"pwsh is {found}. PowerShell modules need PSResourceGet 1.1 or later. Use PowerShell 7.5 or later, or run Install-PSResource Microsoft.PowerShell.PSResourceGet.";
    }

    public void Stage(string staging, string work, IReadOnlyList<PackageMetadata> packages)
    {
        Directory.CreateDirectory(work);
        string script = Path.Combine(work, Script);
        File.WriteAllBytes(script, Resource(Script));

        PowerShellModuleReport report = new PowerShellModuleReport();
        foreach (ModulePlan action in run.Plan.Modules)
            report.Add(PackModule(action, staging, work, script, packages));

        run.Summary.AddReport(report.Render());
    }

    private PowerShellModuleResult PackModule(ModulePlan action, string staging, string work, string script, IReadOnlyList<PackageMetadata> packages)
    {
        string name = action.Id;
        string source = Path.GetDirectoryName(action.Path)!;
        string target = Path.Combine(staging, "modules", name);
        ModuleFiles.Copy(action.Location, source, ModuleFiles.List(run, source), target);

        List<PublishedProject> published = [];

        for (int index = 0; index < action.Projects.Count; index++)
        {
            string project = action.Projects[index];
            string output = Path.Combine(work, name, index.ToString(CultureInfo.InvariantCulture));
            (string targetFileName, string packageId) = run.DotNet.Publish(project, action.Step.Framework, output);
            string assembly = Path.Combine(output, targetFileName);
            published.Add(new PublishedProject(project, output, packageId, ModuleVersion.ReadInformationalVersion(assembly)));
        }

        int libraries = ModuleFiles.MergeLibraries(published, Path.Combine(target, "lib"));
        string version = ModuleVersion.Check(action.Location, published, packages, run.Options.ExpectedVersion);
        (string moduleVersion, string? prerelease) = ModuleVersion.Split(version);
        string destination = Directory.CreateDirectory(Path.Combine(work, name, "package")).FullName;

        // Only paths and versions go on the command line, which Builder logs.
        List<string> arguments = ["-NoLogo", "-NoProfile", "-NonInteractive", "-File", script, "-Module", target, "-Version", moduleVersion, "-Destination", destination];
        if (prerelease != null)
            arguments.AddRange(["-Prerelease", prerelease]);

        string? smokeTest = action.SmokeTest;
        if (smokeTest != null)
            arguments.AddRange(["-SmokeTest", smokeTest]);

        if (run.ReleaseValidation)
            arguments.Add("-Release");

        run.Process.Run(run.PowerShellPath ?? throw new InvalidOperationException("pwsh is not on PATH."), arguments, run.Root);

        string packageVersion = prerelease == null ? moduleVersion : moduleVersion + "-" + prerelease;
        string package = CheckPackage(action.Location, destination, name, packageVersion, run.ReleaseValidation);
        long size = new FileInfo(package).Length;
        string feed = Directory.CreateDirectory(Path.Combine(staging, "packages")).FullName;
        File.Move(package, Path.Combine(feed, Path.GetFileName(package)));

        List<string> checks = ["manifest", "import", "exports"];
        if (smokeTest != null)
            checks.Add("smoke test");

        if (run.ReleaseValidation)
            checks.Add("release metadata");

        return new PowerShellModuleResult(name, packageVersion, prerelease, libraries, size, checks);
    }

    // Each compression runs in its own directory so another module cannot mask missing or extra files.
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
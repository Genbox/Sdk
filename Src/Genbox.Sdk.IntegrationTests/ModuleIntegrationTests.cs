using System.IO.Compression;
using System.Text;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Builder.Packaging;
using Genbox.Sdk.Tests;
using NuGet.Versioning;

namespace Genbox.Sdk.Builder.Tests;

public sealed class ModuleIntegrationTests : IDisposable
{
    private readonly TestDirectory _directory = new TestDirectory();

    public void Dispose() => _directory.Dispose();
    private const string Manifest = """
                                    @{
                                        # The version comes from the build.
                                        RootModule        = 'Test.Module.psm1'
                                        ModuleVersion     = '0.0.0'
                                        GUID              = '6f0e3a52-41c7-4d38-9a43-0d2f2c1b7a11'
                                        Author            = 'Test'
                                        Description       = 'Greets people.'
                                        FunctionsToExport = @('Get-Greeting')
                                        CmdletsToExport   = @()
                                        AliasesToExport   = @()
                                        PrivateData = @{
                                            PSData = @{
                                                Tags       = @('greetings') # Gallery search terms
                                                ProjectUri = 'https://example.invalid/project'
                                                LicenseUri = 'https://example.invalid/license'
                                            }
                                        }
                                    }
                                    """;

    // Probing starts a process, so do it once. Unlike the CI runners, a developer machine might not have PowerShell 7.4 with PSResourceGet 1.1.
    private static readonly Lazy<bool> PowerShellAvailable = new Lazy<bool>(() =>
    {
        try
        {
            new ProcessRunner().Capture("pwsh", ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", "if ($PSVersionTable.PSVersion -lt [version]'7.4' -or !(Get-Module -ListAvailable Microsoft.PowerShell.PSResourceGet | Where-Object Version -ge ([version]'1.1.0'))) { exit 1 }"], Path.GetTempPath());
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    });

    private static BuildStep[] Settings(string? smokeTest = null) => [new Solution("Lib.slnx"), new PowerShellModule("Module/Test.Module/Test.Module.psd1") { Projects = ["Lib/Lib.csproj"], SmokeTest = smokeTest }];

    private static void RequirePowerShell() => Assert.SkipUnless(PowerShellAvailable.Value, "Needs pwsh 7.4 or later with PSResourceGet 1.1 or later.");

    private string WriteModule(string manifest = Manifest)
    {
        string module = Path.Combine(_directory.Root, "Module", "Test.Module");
        _directory.Write("Module/Test.Module/Test.Module.psd1", manifest);
        _directory.Write("Module/Test.Module/Test.Module.psm1", "function Get-Greeting([string]$Name) { \"Hello, $Name\" }\n");
        return module;
    }

    // Runs the embedded script like Builder does, and returns its output and whether it succeeded.
    private (bool Succeeded, string Output) RunScript(string module, params string[] arguments)
    {
        string script = _directory.Write("work/PowerShellModule.ps1", Encoding.UTF8.GetString(BuildFiles.Resource("PowerShellModule.ps1")));
        string destination = Directory.CreateDirectory(Path.Combine(_directory.Root, "packages")).FullName;
        List<string> diagnostics = [];
        ProcessRunner runner = new ProcessRunner(diagnostics.Add);

        try
        {
            string output = runner.Capture("pwsh", ["-NoLogo", "-NoProfile", "-NonInteractive", "-File", script, "-Module", module, "-Destination", destination, .. arguments], _directory.Root);
            return (true, output);
        }
        catch (InvalidOperationException error)
        {
            return (false, string.Join('\n', diagnostics.Append(error.Message)));
        }
    }

    private void WriteLibrary(string versions)
    {
        _directory.Write("NuGet.Config", "<configuration><packageSources><clear /></packageSources></configuration>");
        _directory.UseSdkPackaging();
        _directory.Write("Lib.slnx", """<Solution><Project Path="Lib/Lib.csproj" /></Solution>""");
        _directory.Write("Lib/Lib.csproj", $"""
                                            <Project Sdk="Microsoft.NET.Sdk">
                                              <PropertyGroup>
                                                <TargetFramework>net10.0</TargetFramework>
                                                {versions}
                                                <GenerateDocumentationFile>true</GenerateDocumentationFile>
                                              </PropertyGroup>
                                            </Project>
                                            """);

        _directory.Write("Lib/Greeter.cs", """
                                           /// <summary>Greets people.</summary>
                                           public static class Greeter
                                           {
                                               /// <summary>Greets someone.</summary>
                                               public static string Hello(string name) => "Hello, " + name;
                                           }
                                           """);
    }

    // The PowerShell Gallery cannot delete a version, so scratch files and build outputs must stay out of the package.
    [Fact]
    public void LocalModulesUseWorkingFilesAndReleasesRequireACleanModuleDirectory()
    {
        using TestRepository repository = new TestRepository();
        repository.Files.Write(".gitignore", "bin/\n*.log\n");
        string manifest = repository.Files.Write("Module/Test.Module/Test.Module.psd1", "committed");
        repository.Files.Write("Module/Test.Module/ Helper.ps1");
        repository.Files.Write("Module/Test.Module/Private/Helpers.ps1");
        string deleted = repository.Files.Write("Module/Test.Module/Deleted.ps1");
        repository.Files.Write("Module/Other.txt");
        repository.Commit();

        string source = Path.GetDirectoryName(manifest)!;
        using BuildSession local = repository.Files.Session(Settings(), "pack");
        using BuildSession release = repository.Files.Session(Settings(), "pack", "--validate-release");
        repository.Files.Write("Module/Other.txt", "changed");
        repository.Files.Write("Module/Test.Module/bin/Debug/Test.dll");
        repository.Files.Write("Module/Test.Module/trace.log");
        Assert.Equal([" Helper.ps1", "Deleted.ps1", "Private/Helpers.ps1", "Test.Module.psd1"], ModuleFiles.List(release, source));

        File.Delete(deleted);
        Assert.Equal([" Helper.ps1", "Private/Helpers.ps1", "Test.Module.psd1"], ModuleFiles.List(local, source));
        string notes = repository.Files.Write("Module/Test.Module/notes.txt");
        Assert.Equal([" Helper.ps1", "Private/Helpers.ps1", "Test.Module.psd1", "notes.txt"], ModuleFiles.List(local, source));
        RejectChanges("Module/Test.Module/Deleted.ps1, Module/Test.Module/notes.txt");

        File.Delete(notes);
        repository.Files.Write("Module/Test.Module/Deleted.ps1");
        repository.Files.Write("Module/Test.Module/Test.Module.psd1", "changed");
        RejectChanges("Module/Test.Module/Test.Module.psd1");

        repository.Files.Write("Module/Test.Module/Staged.ps1");
        repository.Git("add", "--all");
        Assert.Equal([" Helper.ps1", "Deleted.ps1", "Private/Helpers.ps1", "Staged.ps1", "Test.Module.psd1"], ModuleFiles.List(local, source));
        RejectChanges("Module/Test.Module/Staged.ps1, Module/Test.Module/Test.Module.psd1");

        void RejectChanges(string paths)
        {
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => ModuleFiles.List(release, source));
            Assert.EndsWith($"a release packs only committed module files. Commit or revert changes to {paths}.", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ModulePublishRefreshesStaleStandaloneOutputsAfterASolutionBuild()
    {
        RequirePowerShell();
        WriteLibrary("<Version>1.2.3</Version>");
        WriteModule();
        _directory.Write("Lib/Directory.Build.props", """
                                                      <Project>
                                                        <PropertyGroup>
                                                          <BaseOutputPath>bin/$(SolutionName)/</BaseOutputPath>
                                                          <BaseIntermediateOutputPath>obj/$(SolutionName)/</BaseIntermediateOutputPath>
                                                          <DefaultItemExcludes>$(DefaultItemExcludes);obj/**;bin/**</DefaultItemExcludes>
                                                        </PropertyGroup>
                                                      </Project>
                                                      """);

        using (BuildSession seed = _directory.Session(Settings(), "pack"))
            seed.DotNet.Build(Path.Combine(_directory.Root, "Lib", "Lib.csproj"));

        string assembly = Path.Combine(_directory.Root, "Lib", "bin", "Release", "net10.0", "Lib.dll");
        byte[] stale = File.ReadAllBytes(assembly);
        _directory.Write("Lib/Greeter.cs", """internal static class Greeter { internal const string Payload = "new"; }""");

        using BuildSession session = _directory.Session(Settings(), "pack", "--validate-release", "--expected-version", "1.2.3");
        BuildTasks.Execute(session);

        string package = Path.Combine(session.PowerShellModules, "packages", "Test.Module.1.2.3.nupkg");
        string expanded = Path.Combine(_directory.Root, "expanded");
        ZipFile.ExtractToDirectory(package, expanded);
        byte[] packed = File.ReadAllBytes(Path.Combine(expanded, "lib", "Lib.dll"));
        Assert.NotEqual(stale, packed);
        Assert.Equal(File.ReadAllBytes(assembly), packed);
    }

    // The modules are checked before packages/ is replaced, so a failed module keeps both outputs of the earlier run.
    [Fact]
    public void ModuleWithAnotherVersionThanThePackageOfItsProjectKeepsTheEarlierOutputs()
    {
        WriteLibrary("<Version>1.2.3</Version><PackageVersion>1.2.4</PackageVersion>");
        WriteModule();
        string packages = _directory.Write("out/packages/Lib.1.0.0.nupkg", "previous");
        string modules = _directory.Write("out/powershell/packages/Test.Module.1.0.0.nupkg", "previous");
        BuildStep[] settings = [new Solution("Lib.slnx", Package.Tool("Lib")), new PowerShellModule("Module/Test.Module/Test.Module.psd1") { Projects = ["Lib/Lib.csproj"] }];
        using BuildSession session = _directory.Session(settings, "pack", "--output", "out");

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => BuildTasks.Execute(session));

        Assert.Equal($"Actions[1]: the module has version 1.2.3, but the package Lib of {Path.Combine(_directory.Root, "Lib", "Lib.csproj")} has version 1.2.4.", error.Message);
        Assert.Equal("previous", File.ReadAllText(packages));
        Assert.Equal("previous", File.ReadAllText(modules));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(packages)!));
        Assert.Empty(Directory.GetDirectories(session.Output, ".pack"));
    }

    // The whole pipeline: publish the project, merge lib/, version, pack, check, and report. Both modules write to one staging directory.
    [Fact]
    public void PackPublishesTheProjectsIntoTheModules()
    {
        RequirePowerShell();
        WriteLibrary("<Version>1.2.3-alpha.0.5</Version>");
        const string psm1 = "Add-Type -Path (Join-Path $PSScriptRoot 'lib/Lib.dll')\nfunction Get-Greeting([string]$Name) { [Greeter]::Hello($Name) }\n";
        WriteModule();
        _directory.Write("Module/Test.Module/Test.Module.psm1", psm1);
        _directory.Write("Module/Second.Module/Second.Module.psd1", Manifest.Replace("Test.Module.psm1", "Second.Module.psm1", StringComparison.Ordinal));
        _directory.Write("Module/Second.Module/Second.Module.psm1", psm1);
        _directory.Write("Smoke.ps1", "if ((Get-Greeting Ada) -ne 'Hello, Ada') { throw 'Unexpected greeting' }");
        BuildStep[] settings =
        [
            new Solution("Lib.slnx"),
            new PowerShellModule("Module/Test.Module/Test.Module.psd1") { Projects = ["Lib/Lib.csproj"], SmokeTest = "Smoke.ps1" },
            new PowerShellModule("Module/Second.Module/Second.Module.psd1") { Framework = "net10.0", Projects = ["Lib/Lib.csproj"] }
        ];

        using (BuildSession session = _directory.Session(settings, "pack", "--output", "out"))
        {
            TaskValidation.ValidateAll(session);
            BuildTasks.Execute(session);

            string output = session.PowerShellModules;
            Assert.Equal(["Second.Module.1.2.3-alpha05.nupkg", "Test.Module.1.2.3-alpha05.nupkg"], Directory.GetFiles(Path.Combine(output, "packages")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
            Assert.Equal(["modules", "packages"], Directory.GetDirectories(output).Select(Path.GetFileName).Order(StringComparer.Ordinal));

            foreach (string name in (string[])["Test.Module", "Second.Module"])
            {
                Assert.Equal(["Lib.dll"], Directory.GetFiles(Path.Combine(output, "modules", name, "lib")).Select(Path.GetFileName));
                Assert.Contains("Prerelease = 'alpha05'", File.ReadAllText(Path.Combine(output, "modules", name, name + ".psd1")), StringComparison.Ordinal);
            }

            Assert.False(Directory.Exists(session.Packages));
            Assert.Empty(Directory.GetDirectories(session.Output, ".pack"));

            string report = session.Summary.Render(session.Action, session.Plan.Stages, 0);
            long size = new FileInfo(Path.Combine(output, "packages", "Test.Module.1.2.3-alpha05.nupkg")).Length;
            Assert.Contains($"| Test.Module | 1.2.3-alpha05 | alpha05 | 1 | {size} | manifest, import, exports, smoke test | No (prerelease) |", report, StringComparison.Ordinal);
            Assert.Contains("| Second.Module | 1.2.3-alpha05 | alpha05 | 1 | ", report, StringComparison.Ordinal);
            Assert.Equal("Test.Module", PackageMetadata.Read(Path.Combine(output, "packages", "Test.Module.1.2.3-alpha05.nupkg"), false, "1.2.3-alpha05").Id);
        }

        // A failing smoke test keeps the last good modules.
        _directory.Write("Smoke.ps1", "throw 'Broken'");
        using BuildSession failed = _directory.Session(Settings("Smoke.ps1"), "pack", "--output", "out", "--expected-version", "1.2.3-alpha.0.5");
        Assert.Throws<InvalidOperationException>(() => BuildTasks.Execute(failed));
        Assert.True(File.Exists(Path.Combine(failed.PowerShellModules, "packages", "Test.Module.1.2.3-alpha05.nupkg")));
        Assert.Empty(Directory.GetDirectories(failed.Output, ".pack"));
    }

    [Theory]
    [InlineData("throw 'Unexpected greeting'", "Unexpected greeting")]
    [InlineData("exit 3", "exited with code 3")]
    public void ScriptFailsWhenTheSmokeTestFails(string smokeTest, string expected)
    {
        RequirePowerShell();
        string module = WriteModule();
        string script = _directory.Write("Smoke.ps1", smokeTest);

        (bool succeeded, string output) = RunScript(module, "-Version", "1.2.3", "-SmokeTest", script);

        Assert.False(succeeded);
        Assert.Contains(expected, output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(Path.Combine(_directory.Root, "packages")));
    }

    [Theory]
    [InlineData("ModuleVersion     = '0.0.0'", "", "set ModuleVersion = '0.0.0'")]
    [InlineData("Author            = 'Test'", "", "missing required metadata: Author")]
    [InlineData("Greets people.", "  ", "missing required metadata: Description")]
    [InlineData("PSData = @{", "Other = @{", "add a PrivateData.PSData hashtable")]
    [InlineData("Tags ", "Prerelease = 'beta'\n            Tags ", "without a Prerelease entry")]
    [InlineData("FunctionsToExport = @('Get-Greeting')", "FunctionsToExport = @('Get-Greeting', 'Get-Other')", "FunctionsToExport lists Get-Greeting, Get-Other, but the module exports Get-Greeting")]
    public void ScriptRejectsManifestsThatItCannotPack(string text, string replacement, string expected)
    {
        RequirePowerShell();
        string module = WriteModule(Manifest.Replace(text, replacement, StringComparison.Ordinal));

        (bool succeeded, string output) = RunScript(module, "-Version", "1.2.3");

        Assert.False(succeeded);
        Assert.Contains(expected, output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(Path.Combine(_directory.Root, "packages")));
    }

    [Fact]
    public void ScriptRejectsPlaceholdersOnlyInReleases()
    {
        RequirePowerShell();
        string module = WriteModule(Manifest.Replace("Greets people.", "TODO", StringComparison.Ordinal));

        Assert.True(RunScript(module, "-Version", "1.2.3").Succeeded);
        File.Delete(Path.Combine(_directory.Root, "packages", "Test.Module.1.2.3.nupkg"));
        WriteModule(Manifest.Replace("Greets people.", "TODO", StringComparison.Ordinal));

        (bool succeeded, string output) = RunScript(module, "-Version", "1.2.3", "-Release");
        Assert.False(succeeded);
        Assert.Contains("replace the TODO placeholders before a release", output, StringComparison.Ordinal);
    }

    // New-ModuleManifest in Windows PowerShell writes UTF-16 with a byte order mark.
    [Fact]
    public void ScriptSetsTheVersionAndKeepsTheRestOfAUtf16Manifest()
    {
        RequirePowerShell();
        string module = WriteModule();
        string manifest = Path.Combine(module, "Test.Module.psd1");
        File.WriteAllText(manifest, Manifest, Encoding.Unicode);

        (bool succeeded, string output) = RunScript(module, "-Version", "1.2.3", "-Prerelease", "alpha05", "-Release");
        Assert.True(succeeded, output);

        string expected = Manifest.Replace("'0.0.0'", "'1.2.3'", StringComparison.Ordinal)
                                  .Replace("PSData = @{", "PSData = @{ Prerelease = 'alpha05';", StringComparison.Ordinal);

        Assert.Equal(expected.ReplaceLineEndings(), File.ReadAllText(manifest).ReplaceLineEndings());

        string package = Path.Combine(_directory.Root, "packages", "Test.Module.1.2.3-alpha05.nupkg");
        Assert.Equal(new PackageMetadata("Test.Module", NuGetVersion.Parse("1.2.3-alpha05"), ""), PackageMetadata.Read(package, true, "1.2.3-alpha05"));
        using ZipArchive archive = ZipFile.OpenRead(package);
        Assert.NotNull(archive.GetEntry("Test.Module.psm1"));
    }

    [Fact]
    public void SmokeTestWritesStayOutOfTheModuleAndItsNumericPrereleasePackage()
    {
        RequirePowerShell();
        WriteLibrary("<Version>1.2.3-0.1</Version>");
        WriteModule();
        _directory.Write("Smoke.ps1", """
                                      $base = (Get-Module Test.Module).ModuleBase
                                      if (!(Test-Path -LiteralPath (Join-Path $base 'Test.Module.nuspec'))) { throw 'Expected an extracted package' }
                                      Set-Content -LiteralPath (Join-Path $base 'import-cache.txt') -Value 'cache'
                                      """);

        using BuildSession session = _directory.Session(Settings("Smoke.ps1"), "pack", "--output", "out[1]");
        BuildTasks.Execute(session);

        string package = Path.Combine(session.PowerShellModules, "packages", "Test.Module.1.2.3-pre01.nupkg");
        string expanded = Path.Combine(_directory.Root, "expanded");
        ZipFile.ExtractToDirectory(package, expanded);
        Assert.False(File.Exists(Path.Combine(expanded, "import-cache.txt")));
        Assert.False(File.Exists(Path.Combine(session.PowerShellModules, "modules", "Test.Module", "import-cache.txt")));
        Assert.Equal("1.2.3-pre01", PackageMetadata.Read(package, false, "").Version.OriginalVersion);
        Assert.Contains("Prerelease = 'pre01'", File.ReadAllText(Path.Combine(expanded, "Test.Module.psd1")), StringComparison.Ordinal);
        string greeting = session.Process.Capture("pwsh", ["-NoProfile", "-NonInteractive", "-Command", "Import-Module ./Test.Module.psd1; Get-Greeting Ada"], expanded);
        Assert.Equal("Hello, Ada", greeting.Trim());
    }
}
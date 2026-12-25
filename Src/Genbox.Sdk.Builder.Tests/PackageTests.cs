using System.IO.Compression;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Packaging;
using Genbox.Sdk.Tests;
using Meziantou.Framework.NuGetPackageValidation;

namespace Genbox.Sdk.Builder.Tests;

public sealed class PackageTests : IDisposable
{
    private readonly TestDirectory _directory = new TestDirectory();

    public void Dispose() => _directory.Dispose();

    public static TheoryData<Package[], string> IdentityPolicies => new TheoryData<Package[], string>
    {
        { [Package.Tool("Lib"), Package.Tool("Other")], "Missing expected packages: Other" },
        { [Package.Tool("Other")], "Unexpected package 'Lib'" }
    };

    private BuildSession PackSession(Package[]? policy = null, params string[] args) => _directory.Session(TestSessions.PackageSettings(policy), ["pack", "--output", "out", .. args]);

    // Each project packs into its own directory, as StagePackages.targets does.
    private string Work(string project) => Directory.CreateDirectory(Path.Combine(_directory.Root, "out", "work", "Lib", project)).FullName;

    private void AddPackage(string id, bool symbols = false, string asset = "lib/net10.0/Lib.dll", string? fileName = null, string description = "Useful library", string tags = "records", string version = "1.2.3", string dependencies = "")
    {
        fileName ??= $"{id}.{version}";
        string packages = Work(fileName);
        File.WriteAllText(Path.Combine(packages, "project.assets.path"), _directory.Write("project.assets.json", """{ "libraries": {} }"""));

        void WriteArchive(string extension, string entry)
        {
            using ZipArchive archive = ZipFile.Open(Path.Combine(packages, fileName + extension), ZipArchiveMode.Create);
            archive.CreateEntry(entry);
            using StreamWriter writer = new StreamWriter(archive.CreateEntry(id + ".nuspec").Open());
            writer.Write($"<package xmlns=\"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd\"><metadata><id>{id}</id><version>{version}</version><authors></authors><description>{description}</description><tags>{tags}</tags>{dependencies}</metadata></package>");
        }

        WriteArchive(".nupkg", asset);
        if (symbols)
            WriteArchive(".snupkg", Path.ChangeExtension(asset, ".pdb"));
    }

    [Theory]
    [InlineData("[1.2.3]", "1.2.3", true)]
    [InlineData("[1.2.3,2.0.0)", "2.0.0", false)]
    [InlineData("2.0.0", "1.0.0", false)]
    [InlineData("1.2.3", "1.2.3-rc.2", false)]
    [InlineData("[1.2.3-rc.1,1.2.3)", "1.2.3-rc.2", true)]
    public void Collect_DependencyOnStagedPackage_ChecksEveryGroupAgainstStagedVersion(string range, string version, bool valid)
    {
        AddPackage("App", dependencies: $"""
                                         <dependencies>
                                           <group targetFramework="net8.0">
                                             <dependency id="Lib" version="1.0.0" />
                                             <dependency id="External" version="5.0.0" />
                                           </group>
                                           <group targetFramework="net10.0"><dependency id="LIB" version="{range}" /></group>
                                         </dependencies>
                                         """);

        AddPackage("Lib", version: version);
        using BuildSession session = PackSession([Package.Tool("App"), Package.Tool("Lib")]);

        if (valid)
        {
            Collect(session);
            return;
        }

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Collect(session));
        Assert.Contains("App requires LIB", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"staged version is {version}", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("bad id")]
    [InlineData("Tools..Helpers")]
    public void Collect_InvalidPackageIdWithoutReleaseValidation_Throws(string id)
    {
        AddPackage(id, true);
        using BuildSession session = PackSession();
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Collect(session));
        Assert.Contains("package ID", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Collect_LibraryWithoutSymbols_Throws()
    {
        AddPackage("Lib");
        using BuildSession session = PackSession([Package.Library("Lib")]);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Collect(session));
        Assert.Contains("Lib.1.2.3.snupkg", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validation_LibraryRelease_RequiresPushedSourcesSymbolsAndDocumentation()
    {
        Package[] policy = [Package.Library("Lib"), Package.Tool("Tool")];
        using BuildSession session = PackSession(policy, "--validate-release");
        Assert.True(session.ChecksPushedSources);
        Assert.Contains(NuGetPackageValidationRules.Symbols, policy[0].Validation.Rules);
        Assert.Contains(NuGetPackageValidationRules.XmlDocumentationMustBePresent, policy[0].Validation.Rules);
    }

    [Fact]
    public void Collect_MixedPackageSet_ChecksEachDeclaration()
    {
        Package[] policy = [Package.Library("Corp.Lib"), Package.Tool("Corp.Tool"), Package.SourceGenerator("Corp.Generator")];
        AddPackage("Corp.Lib", true);
        AddPackage("Corp.Tool", asset: "tools/net10.0/any/Tool.dll");
        AddPackage("Corp.Generator", asset: "analyzers/dotnet/cs/Generator.dll");
        using BuildSession session = PackSession(policy);
        Collect(session);
        string report = session.Summary.Render(session.Action, session.Plan.Stages, 0);
        Assert.Contains("## NuGet packages", report, StringComparison.Ordinal);
        Assert.DoesNotContain(PackageValidation.Common.Description, report, StringComparison.Ordinal);
        long size = new FileInfo(Path.Combine(session.Packages, "Corp.Generator.1.2.3.nupkg")).Length;
        Assert.Contains($"| Corp.Generator | 1.2.3 | C# analyzer | {size} | — |", report, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Genbox.toDo", "Useful library", "records", "package ID")]
    [InlineData("Genbox.ReplaceMe", "Useful library", "records", "package ID")]
    [InlineData("Lib", "Package Description", "records", "description")]
    [InlineData("Lib", "Todo: later", "records", "description")]
    [InlineData("Lib", "   ", "records", "description")]
    [InlineData("Lib", "Useful library", " ; , ; ", "tags")]
    [InlineData("Lib", "Useful library", "TODO", "tags")]
    [InlineData("Lib", "Useful library", "", "tags")]
    public void Collect_PlaceholderMetadata_ThrowsOnlyForRelease(string id, string description, string tags, string field)
    {
        Package[] policy = [Package.Tool(id)];
        AddPackage(id, description: description, tags: tags);
        using (BuildSession ordinary = PackSession(policy))
            Collect(ordinary);

        AddPackage(id, description: description, tags: tags);
        using BuildSession release = PackSession(policy, "--validate-release");
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Collect(release));
        Assert.Contains(field, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void IsValidId_LongId_AllowsAtMostOneHundredCharacters()
    {
        Assert.True(PackageMetadata.IsValidId(new string('a', 100)));
        Assert.False(PackageMetadata.IsValidId(new string('a', 101)));
    }

    [Fact]
    public void Validation_PrivateLibrary_RequiresSymbolsAndDocumentationWithoutSourceLink()
    {
        Package[] policy = [Package.PrivateLibrary("Lib")];
        Assert.True(policy[0].Validation.RequiresSymbols);
        Assert.False(policy[0].Validation.ValidatesSourceLink);
        Assert.Contains(NuGetPackageValidationRules.XmlDocumentationMustBePresent, policy[0].Validation.Rules);
        using BuildSession session = PackSession(policy, "--validate-release");
        Assert.False(session.ChecksPushedSources);
        Assert.DoesNotContain(NuGetPackageValidationRules.Symbols, policy[0].Validation.Rules);
    }

    [Theory]
    [InlineData("analyzers/dotnet/Microsoft.CodeAnalysis.dll")]
    [InlineData("analyzers/dotnet/roslyn4.14/cs/microsoft.codeanalysis.csharp.dll")]
    public void Collect_GeneratorWithCompilerAssembly_Throws(string file)
    {
        AddPackage("Lib", asset: file);
        using BuildSession session = PackSession([Package.SourceGenerator("Lib")]);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Collect(session));

        Assert.Contains(file, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Collect_DuplicateIdsUnderDifferentFileNames_Throws()
    {
        AddPackage("Lib", true);
        AddPackage("LIB", true, fileName: "Another.1.2.3");
        using BuildSession session = PackSession();
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Collect(session));
        Assert.Contains("Duplicate package ID", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Collect_LegacySymbols_ThrowsWithSnupkgAdvice()
    {
        AddPackage("Lib");
        using BuildSession session = PackSession();
        File.WriteAllText(Path.Combine(Work("Lib.1.2.3"), "Lib.1.2.3.symbols.nupkg"), "");
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Collect(session));
        Assert.Contains("SymbolPackageFormat=snupkg", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("bad", "1.0.0")]
    [InlineData("1.0.0", "[bad]")]
    public void Collect_MalformedNuGetVersion_Throws(string version, string range)
    {
        AddPackage("App", version: version, dependencies: $"""<dependencies><dependency id="External" version="{range}" /></dependencies>""");
        using BuildSession session = PackSession();
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Collect(session));
        Assert.Contains("invalid .nuspec", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Collect_OrphanSymbols_Throws()
    {
        AddPackage("Lib", true);
        using BuildSession session = PackSession([Package.Library("Lib")]);
        File.WriteAllText(Path.Combine(Work("Lib.1.2.3"), "Other.snupkg"), "unpaired");

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Collect(session));
        Assert.Contains("No matching NuGet package", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Collect_UnexpectedVersion_Throws()
    {
        AddPackage("Lib");
        using BuildSession session = PackSession(null, "--expected-version", "2.0.0");
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Collect(session));

        Assert.Contains("version 1.2.3 does not match expected 2.0.0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_ReleaseWithPlaceholderWordsInMeaningfulMetadata_AcceptsPackage()
    {
        Package[] policy = [Package.PrivateLibrary("Genbox.ToDo.Tools-2_0")];
        AddPackage("Genbox.ToDo.Tools-2_0", true, description: "Parses a user's TODO lists, including CSV and XML.", tags: "todo-list;project management");
        using BuildSession session = PackSession(policy);
        Collect(session);
        string file = Assert.Single(Directory.GetFiles(session.Packages, "*.nupkg"));
        Assert.Equal("Genbox.ToDo.Tools-2_0", PackageMetadata.Read(file, true, null).Id);
    }

    [Fact]
    public void Collect_ReleaseWithFailedRule_ReportsRule()
    {
        Package[] policy = [Package.Tool("Lib")];
        AddPackage("Lib", asset: "content/Lib.txt");
        using BuildSession session = PackSession(policy, "--validate-release");
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Collect(session));
        Assert.StartsWith("Package validation failed:", error.Message, StringComparison.Ordinal);
        Assert.Contains("Lib.1.2.3.nupkg: NPV", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(IdentityPolicies))]
    public void Collect_FileNameDiffersFromManifest_ValidatesManifestIdentity(Package[] policy, string expected)
    {
        AddPackage("Lib", fileName: "Other.1.2.3");
        using BuildSession session = PackSession(policy);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Collect(session));
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    private static void Collect(BuildSession session) => new PackageService(session).Collect(session.Packages, Path.Combine(session.Output, "work"));
}
using System.IO.Compression;
using System.Reflection;
using Genbox.Sdk.Builder.Packaging;
using Genbox.Sdk.Tests;
using NuGet.Versioning;

namespace Genbox.Sdk.Builder.Tests;

public sealed class PowerShellModuleTests : IDisposable
{
    private readonly TestDirectory _directory = new TestDirectory();

    public void Dispose() => _directory.Dispose();

    private string WritePackage(string id, string version, string? fileName = null)
    {
        string path = Path.Combine(_directory.Root, "packages", fileName ?? $"{id}.{version}.nupkg");
        File.Delete(path);
        using ZipArchive archive = ZipFile.Open(path, ZipArchiveMode.Create);
        using StreamWriter writer = new StreamWriter(archive.CreateEntry(id + ".nuspec").Open());
        writer.Write($"""<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata><id>{id}</id><version>{version}</version><description>Greets people.</description></metadata></package>""");
        return path;
    }

    [Fact]
    public void CheckPackage_WithOtherOrMissingPackages_AcceptsOnlyNewModulePackage()
    {
        string destination = Directory.CreateDirectory(Path.Combine(_directory.Root, "packages")).FullName;

        string Check() => PowerShellModuleService.CheckPackage("Actions[1]", destination, "Test.Module", "1.2.3", false);
        string Failure() => Assert.Throws<InvalidOperationException>(Check).Message;

        Assert.Equal("Actions[1]: expected Compress-PSResource to write Test.Module.1.2.3.nupkg, but it wrote nothing.", Failure());

        string wrongName = WritePackage("Test.Module", "1.2.4");
        Assert.Equal("Actions[1]: expected Compress-PSResource to write Test.Module.1.2.3.nupkg, but it wrote Test.Module.1.2.4.nupkg.", Failure());

        string package = WritePackage("Test.Module", "1.2.3");
        Assert.Equal("Actions[1]: expected Compress-PSResource to write Test.Module.1.2.3.nupkg, but it wrote Test.Module.1.2.3.nupkg, Test.Module.1.2.4.nupkg.", Failure());

        File.Delete(wrongName);
        Assert.Equal(package, Check());

        WritePackage("Other.Module", "1.2.3", "Test.Module.1.2.3.nupkg");
        Assert.Equal($"{package}: expected the package ID 'Test.Module', got 'Other.Module'.", Failure());
    }

    // A repository can pack an analyzer with its own PackageVersion in the same run as the module.
    [Fact]
    public void Check_PackageOfOtherProject_AllowsAnotherVersion()
    {
        PackageMetadata[] packages = [new PackageMetadata("Lib", NuGetVersion.Parse("1.2.3"), "net10.0"), new PackageMetadata("Lib.Generator", NuGetVersion.Parse("0.4.0"), "netstandard2.0")];

        Assert.Equal("1.2.3", ModuleVersion.Check("Actions[0]", [new PublishedProject("A.csproj", "A", "Lib", "1.2.3")], packages, null));
    }

    [Fact]
    public void Check_ProjectPackageOrExpectedVersionDiffers_Throws()
    {
        PublishedProject[] assemblies = [new PublishedProject("A.csproj", "A", "Lib", "1.2.3"), new PublishedProject("B.csproj", "B", "B", "1.2.3")];
        PackageMetadata[] packages = [new PackageMetadata("lib", NuGetVersion.Parse("1.2.3"), "net10.0")];

        Assert.Equal("1.2.3", ModuleVersion.Check("Actions[0]", assemblies, packages, "1.2.3"));
        Assert.Contains("B.csproj has version 1.2.4, but A.csproj has version 1.2.3", Assert.Throws<InvalidOperationException>(() => ModuleVersion.Check("Actions[0]", [new PublishedProject("A.csproj", "A", "A", "1.2.3"), new PublishedProject("B.csproj", "B", "B", "1.2.4")], [], null)).Message, StringComparison.Ordinal);
        Assert.Contains("the package lib of A.csproj has version 1.2.3", Assert.Throws<InvalidOperationException>(() => ModuleVersion.Check("Actions[0]", [new PublishedProject("A.csproj", "A", "Lib", "1.2.4")], packages, null)).Message, StringComparison.Ordinal);
        Assert.Equal("Actions[0]: version 1.2.3 does not match expected 2.0.0.", Assert.Throws<InvalidOperationException>(() => ModuleVersion.Check("Actions[0]", assemblies, [], "2.0.0")).Message);
    }

    [Fact]
    public void Copy_WithSubfoldersAndLib_KeepsSubfoldersAndRejectsLib()
    {
        string source = Path.GetDirectoryName(_directory.Write("Module/Test.Module/Test.Module.psd1", "manifest"))!;
        _directory.Write("Module/Test.Module/Private/Helpers/Format.ps1", "helpers");
        _directory.Write("Module/Test.Module/en-US/about_Test.Module.help.txt", "help");
        string target = Path.Combine(_directory.Root, "staged");

        ModuleFiles.Copy("Actions[0]", source, ["Test.Module.psd1", "Private/Helpers/Format.ps1", Path.Combine("en-US", "about_Test.Module.help.txt")], target);

        Assert.Equal("helpers", File.ReadAllText(Path.Combine(target, "Private", "Helpers", "Format.ps1")));
        Assert.Equal("help", File.ReadAllText(Path.Combine(target, "en-US", "about_Test.Module.help.txt")));
        Assert.Equal(3, Directory.GetFiles(target, "*", SearchOption.AllDirectories).Length);
        Assert.Contains("remove the lib folder", Assert.Throws<InvalidOperationException>(() => ModuleFiles.Copy("Actions[0]", source, ["Lib/Stale.dll"], Path.Combine(_directory.Root, "other"))).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2.0")]
    [InlineData("longer")]
    public void MergeLibraries_DifferentFilesAtSamePath_Throws(string content)
    {
        string first = Path.GetDirectoryName(_directory.Write("publish/0/Shared.dll", "1.0"))!;
        string second = Path.GetDirectoryName(_directory.Write("publish/1/shared.DLL", content))!;

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => ModuleFiles.MergeLibraries([new PublishedProject("A.csproj", first, "A", "1.0.0"), new PublishedProject("B.csproj", second, "B", "1.0.0")], Path.Combine(_directory.Root, "lib")));
        Assert.Contains("differs between A.csproj and B.csproj", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MergeLibraries_WithRuntimesAndBuildFiles_KeepsOnlyWhatPowerShellLoads()
    {
        string first = Path.Combine(_directory.Root, "publish", "0");
        string second = Path.Combine(_directory.Root, "publish", "1");

        foreach (string directory in (string[])[first, second])
        {
            _directory.Write(Path.Combine(directory, "Shared.dll"), new string('x', 10000));
            _directory.Write(Path.Combine(directory, "runtimes", "win-x64", "native", "native.dll"), "native");
        }

        _directory.Write(Path.Combine(first, "A.dll"), "a");
        _directory.Write(Path.Combine(first, "de", "A.resources.dll"), "satellite");
        foreach (string excluded in (string[])["A.pdb", "A.xml", "A.deps.json", "A.runtimeconfig.json"])
            _directory.Write(Path.Combine(first, excluded), "excluded");

        // Only the XML documentation of an assembly is left out, not cmdlet help or content files.
        _directory.Write(Path.Combine(first, "en-US", "A.dll-Help.xml"), "help");
        _directory.Write(Path.Combine(first, "Data", "mappings.xml"), "content");

        string lib = Path.Combine(_directory.Root, "lib");
        int count = ModuleFiles.MergeLibraries([new PublishedProject("A.csproj", first, "A", "1.0.0"), new PublishedProject("B.csproj", second, "B", "1.0.0")], lib);

        string[] files = Directory.GetFiles(lib, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(lib, file).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["A.dll", "Data/mappings.xml", "Shared.dll", "de/A.resources.dll", "en-US/A.dll-Help.xml", "runtimes/win-x64/native/native.dll"], files);
        Assert.Equal(6, count);
    }

    [Fact]
    public void ReadInformationalVersion_WithBuildMetadata_OmitsMetadata()
    {
        string expected = typeof(PowerShellModuleTests).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

        Assert.Equal(expected, ModuleVersion.ReadInformationalVersion(typeof(PowerShellModuleTests).Assembly.Location));
        Assert.Contains("same assembly name", Assert.Throws<InvalidOperationException>(() => ModuleVersion.ReadInformationalVersion(Path.Combine(_directory.Root, "Missing.dll"))).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("1.2.3--")]
    [InlineData("1.2.3-alpha.01")]
    [InlineData("1.02.3-rc")]
    [InlineData("1.2.3+build")]
    public void Split_UnsupportedVersion_Throws(string version) => Assert.Throws<InvalidOperationException>(() => ModuleVersion.Split(version));

    [Theory]
    [InlineData("1.2.3", "1.2.3", null)]
    [InlineData("1.2.3-alpha.0.5", "1.2.3", "alpha05")]
    [InlineData("1.2.3-0.1", "1.2.3", "pre01")]
    [InlineData("1.2.3-0", "1.2.3", "0")]
    [InlineData("1.2.3-0.rc.1", "1.2.3", "0rc1")]
    [InlineData("10.0.0-rc-1", "10.0.0", "rc1")]
    public void Split_ValidVersion_ReturnsModuleVersionAndPrerelease(string version, string moduleVersion, string? prerelease) => Assert.Equal((moduleVersion, prerelease), ModuleVersion.Split(version));
}
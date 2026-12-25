using System.IO.Compression;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Packaging;
using Genbox.Sdk.Tests;

namespace Genbox.Sdk.Builder.Tests;

public sealed class SolutionPackTests
{
    [Fact]
    public void Execute_MultipleSolutions_PacksOneSetWithDistinctOwners()
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("NuGet.Config", "<configuration><packageSources><clear /></packageSources></configuration>");
        directory.UseSdkPackaging();
        const string project = """
                               <Project Sdk="Microsoft.NET.Sdk">
                                 <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
                               </Project>
                               """;

        foreach (string name in new[] { "One", "Two" })
        {
            directory.Write($"{name}/{name}.csproj", project);
            directory.Write($"{name}.slnx", $"""<Solution><Project Path="{name}/{name}.csproj" /></Solution>""");
        }

        static BuildStep[] Settings(string first, string second) =>
        [
            new Solution("One.slnx", Package.Tool(first)),
            new Solution("Two.slnx", Package.Tool(second))
        ];

        BuildStep[] settings = Settings("One", "Two");

        using (BuildSession pack = directory.Session(settings, "pack"))
        {
            BuildTasks.Execute(pack);
            Assert.Empty(Directory.GetDirectories(pack.Packages));
            Assert.Empty(Directory.GetDirectories(pack.Output, ".pack"));
            Assert.Equal(["One.1.0.0.nupkg", "Two.1.0.0.nupkg"], Directory.GetFiles(pack.Packages, "*.nupkg").Select(Path.GetFileName).Order(StringComparer.Ordinal));
        }

        using (BuildSession wrong = directory.Session(Settings("Two", "One"), "pack"))
        {
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => BuildTasks.Execute(wrong));
            Assert.Contains("Unexpected package", error.Message, StringComparison.Ordinal);
            Assert.Empty(Directory.GetDirectories(wrong.Output, ".pack"));
        }
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("PrivateAssets=\"all\"", false)]
    public void Execute_ProjectReference_ChecksOnlyDependenciesInManifest(string metadata, bool missing)
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("NuGet.Config", "<configuration><packageSources><clear /></packageSources></configuration>");
        directory.UseSdkPackaging();
        directory.Write("Pair.slnx", """
                                     <Solution>
                                       <Project Path="Lib/Lib.csproj"><BuildType Solution="Release|*" Project="Debug" /></Project>
                                       <Project Path="Helper/Helper.csproj"><BuildType Solution="Release|*" Project="Debug" /></Project>
                                     </Solution>
                                     """);

        directory.Write("Helper/Helper.csproj", """
                                                <Project Sdk="Microsoft.NET.Sdk">
                                                  <PropertyGroup>
                                                    <TargetFramework>net10.0</TargetFramework>
                                                    <PackageId>Other.Name</PackageId>
                                                    <IsPackable Condition="'$(Configuration)' == 'Debug'">false</IsPackable>
                                                  </PropertyGroup>
                                                </Project>
                                                """);

        directory.Write("Lib/Directory.Build.props", """
                                                     <Project>
                                                       <PropertyGroup><BaseIntermediateOutputPath>obj/$(SolutionName)/$(Configuration)/</BaseIntermediateOutputPath></PropertyGroup>
                                                     </Project>
                                                     """);

        directory.Write("Lib/Lib.csproj", $"""
                                           <Project Sdk="Microsoft.NET.Sdk">
                                             <PropertyGroup><TargetFrameworks>net10.0</TargetFrameworks></PropertyGroup>
                                             <ItemGroup><ProjectReference Include="../Helper/Helper.csproj" {metadata} /></ItemGroup>
                                           </Project>
                                           """);

        BuildStep[] settings = [new Solution("Pair.slnx", Package.Tool("Lib"))];
        using BuildSession session = directory.Session(settings, "pack");

        if (missing)
        {
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => BuildTasks.Execute(session));
            Assert.Contains("Lib depends on project package 'Other.Name'", error.Message, StringComparison.Ordinal);
            Assert.False(Directory.Exists(session.Packages));
        }
        else
        {
            BuildTasks.Execute(session);
            Assert.Single(Directory.GetFiles(session.Packages, "*.nupkg"));
        }
    }

    [Fact]
    public void Execute_ProjectWithoutSdkPackaging_ReportsRequirement()
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("NuGet.Config", "<configuration><packageSources><clear /></packageSources></configuration>");
        directory.Write("Lib.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
        directory.Write("Lib.slnx", """<Solution><Project Path="Lib.csproj" /></Solution>""");

        using BuildSession session = directory.Session([new Solution("Lib.slnx", Package.Tool("Lib"))], "pack");
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => BuildTasks.Execute(session));
        Assert.Contains("Genbox.Sdk role", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Execute_SolutionConfigurationMapping_ChecksOnlyProducersSelectedByMSBuild(bool customTargets)
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("NuGet.Config", "<configuration><packageSources><clear /></packageSources></configuration>");
        directory.UseSdkPackaging();

        if (customTargets)
        {
            directory.Write("Directory.Solution.props", """
                                                        <Project>
                                                          <PropertyGroup>
                                                            <DirectorySolutionTargetsPath>$(MSBuildThisFileDirectory)Local.targets</DirectorySolutionTargetsPath>
                                                          </PropertyGroup>
                                                        </Project>
                                                        """);
        }

        directory.Write(customTargets ? "Local.targets" : "Directory.Solution.targets", """
                                                                                        <Project>
                                                                                          <Target Name="MarkPack" BeforeTargets="Pack">
                                                                                            <Touch Files="$(SolutionDir)packed.txt" AlwaysCreate="true" />
                                                                                          </Target>
                                                                                        </Project>
                                                                                        """);

        const string project = """
                               <Project Sdk="Microsoft.NET.Sdk">
                                 <PropertyGroup>
                                   <TargetFramework>net10.0</TargetFramework>
                                   <PackageId>Example.Pair</PackageId>
                                   <PackageId Condition="'$(Configuration)' == 'Release' AND '$(MSBuildProjectName)' == 'Second'">Example.Other</PackageId>
                                 </PropertyGroup>
                               </Project>
                               """;

        directory.Write("First/First.csproj", project);
        directory.Write("Second/Second.csproj", project);
        BuildStep[] settings = [new Solution("Pair.slnx", Package.Tool("Example.Pair"))];

        void WriteSolution(string mapping) => directory.Write("Pair.slnx", $"""
                                                                            <Solution>
                                                                              <Project Path="First/First.csproj" />
                                                                              <Project Path="Second/Second.csproj">{mapping}</Project>
                                                                            </Solution>
                                                                            """);

        // Release selects the Debug identity of the second project. Keep the last good output intact.
        WriteSolution("""<BuildType Solution="Release|*" Project="Debug" />""");

        using (BuildSession initial = directory.Session(settings, "pack", "--output", "out"))
        using (PackOutputs outputs = new PackOutputs(initial))
        {
            directory.Write(Path.Combine(outputs.Packages, "previous.nupkg"), "previous");
            outputs.Commit();
        }

        string previous = Path.Combine(directory.Root, "out", "packages", "previous.nupkg");
        string unrelated = directory.Write("out/powershell/user-script.ps1", "keep");

        using (BuildSession failed = directory.Session(settings, "pack", "--output", "out", "--validate-release"))
        {
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => BuildTasks.Execute(failed));
            Assert.Contains("duplicate package output 'Example.Pair.1.0.0.nupkg'", error.Message, StringComparison.Ordinal);
            Assert.Equal("previous", File.ReadAllText(previous));
            Assert.True(File.Exists(Path.Combine(directory.Root, "packed.txt")));
        }

        // In Debug the IDs coincide even without a mapping, but only the first project participates.
        WriteSolution("""<Build Solution="Debug|*" Project="false" />""");
        using BuildSession success = directory.Session(settings, "pack", "--output", "out", "--configuration", "Debug");
        BuildTasks.Execute(success);
        Assert.Equal("keep", File.ReadAllText(unrelated));
        Assert.False(File.Exists(previous));
        using ZipArchive archive = ZipFile.OpenRead(Assert.Single(Directory.GetFiles(success.Packages, "*.nupkg")));
        Assert.NotNull(archive.GetEntry("lib/net10.0/First.dll"));
    }
}
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Tests;

namespace Genbox.Sdk.Builder.Tests;

public sealed class PublishTests
{
    // A module of a multi-targeted project reads the TargetFileName and PackageId of the framework it publishes.
    [Fact]
    public void Publish_MultiTargetedProject_ReturnsSelectedFrameworkProperties()
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("NuGet.Config", "<configuration><packageSources><clear /></packageSources></configuration>");
        string project = directory.Write("Lib/Lib.csproj", """
                                                           <Project Sdk="Microsoft.NET.Sdk">
                                                             <PropertyGroup>
                                                               <TargetFrameworks>net10.0;net10.0-windows</TargetFrameworks>
                                                               <AssemblyName Condition="'$(TargetFramework)' == 'net10.0'">Lib.Modern</AssemblyName>
                                                               <PackageId>My.Lib</PackageId>
                                                             </PropertyGroup>
                                                           </Project>
                                                           """);

        using BuildSession session = directory.Session(TestSessions.PackageSettings(null), "pack", "--binlog", "--property", "RestoreLockedMode=false");
        (string file, string id) = session.DotNet.Publish(project, "net10.0", session.Output);

        Assert.Equal("Lib.Modern.dll", file);
        Assert.True(File.Exists(Path.Combine(session.Output, file)));
        Assert.Equal("My.Lib", id);
    }
}
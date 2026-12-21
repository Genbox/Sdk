# Genbox.Sdk project SDKs

Each project selects one role SDK. Each role package carries the shared settings and its own role files.

| SDK                          | Project conventions                                                                                    |
|------------------------------|--------------------------------------------------------------------------------------------------------|
| `Genbox.Sdk.Library`         | Library packaging, MinVer, reference assemblies, and API validation                                    |
| `Genbox.Sdk.SourceGenerator` | C# Roslyn generator targeting .NET Standard 2.0 with analyzer packaging                                |
| `Genbox.Sdk.Console`         | Console executables, and .NET tool packaging with `PackAsTool`                                         |
| `Genbox.Sdk.Web`             | ASP.NET Core using `Microsoft.NET.Sdk.Web`                                                             |
| `Genbox.Sdk.Test`            | xUnit v3 and Microsoft Testing Platform, with opt-in Verify, and TRX reports and coverage in CI builds |
| `Genbox.Sdk.Benchmark`       | BenchmarkDotNet                                                                                        |
| `Genbox.Sdk.Example`         | Executable examples excluded from coverage and packing                                                 |

The managed `global.json` pins the seven roles and `Genbox.Sdk.Build` to the same version. It also selects the .NET SDK and Microsoft Testing Platform. Copy this file from a starter for the desired release. See [updates](https://github.com/Genbox/Sdk/blob/main/Docs/Repository-Updates.md#update-to-a-newer-release).

Select the role in the project file. Libraries specify their target framework. Console, Web, Test, Example and Benchmark default to `net10.0` and accept explicit single or multiple targets.

```xml
<Project Sdk="Genbox.Sdk.Console">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
</Project>
```

## C# source generators

Use `dotnet new genbox-generator -n MyGenerator` to create a generator with tests and an example. An existing generator can use `<Project Sdk="Genbox.Sdk.SourceGenerator">`. Its DLL goes under `analyzers/dotnet/cs` in the package.

To run it while compiling another Genbox project in the same solution, add `<ProjectReference Include="../MyGenerator/MyGenerator.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" PrivateAssets="all" />` in an `ItemGroup`. See [C# source generators](https://github.com/Genbox/Sdk/blob/main/Docs/Project-Configuration.md#c-source-generators).

## Names

Name the project file without a company prefix, such as `MyTool.csproj`. The SDK adds `Genbox.` to the assembly name, the root namespace, and the package ID in every build: the project above builds `Genbox.MyTool.dll`. Benchmark projects keep their file name as the assembly name, because BenchmarkDotNet looks the project up by it. The [project configuration guide](https://github.com/Genbox/Sdk/blob/main/Docs/Project-Configuration.md) describes [names](https://github.com/Genbox/Sdk/blob/main/Docs/Project-Configuration.md#names), [overrides](https://github.com/Genbox/Sdk/blob/main/Docs/Project-Configuration.md#build-configuration-and-overrides), [switches](https://github.com/Genbox/Sdk/blob/main/Docs/Project-Configuration.md#switches), [central package versions and sibling-project references](https://github.com/Genbox/Sdk/blob/main/Docs/Project-Configuration.md#package-versions-and-project-references), and [CI behaviour](https://github.com/Genbox/Sdk/blob/main/Docs/Project-Configuration.md#tests-and-reports).

## Related tools

The SDKs work with plain `dotnet` commands. [Genbox.Sdk.Builder](https://github.com/Genbox/Sdk/blob/main/Docs/Builder.md) adds a build pipeline and the `update` command, and [Genbox.Sdk.Templates](https://github.com/Genbox/Sdk/blob/main/Src/Genbox.Sdk.Templates/README.md) creates repositories that use both. See [repository setup and updates](https://github.com/Genbox/Sdk/blob/main/Docs/Repository-Updates.md) for adopting the SDKs in an existing repository.

# Configure a Genbox.Sdk project

## Build configuration and overrides

Select a role with the project SDK name. The SDK sets `SdkRole` to `Library`, `SourceGenerator`, `Console`, `Web`, `Test`, `Benchmark`, or `Example`. Changing it after selection fails validation. The nearest `global.json` locates the repository. Pass `-p:RepositoryRoot=<path>` to use a different root. Relative paths resolve from each project.

Library and SourceGenerator default to `OutputType=Library`. Console, Test, Example and Benchmark default to `Exe`. Web inherits the ASP.NET Core SDK default. A project can override the default, for example to share example code in a library.

1. `Genbox.Sdk.Role.props` selects the role, resolves the repository paths and loads the shared defaults. The underlying .NET SDK starts its props imports, including the repository’s standard `Directory.Build.props`.
2. After any custom directory props, `BeforeSdkDefaults.props` applies assembly and namespace defaults to names that are still empty. Local props run before .NET assigns its own defaults. Use `MSBuildProjectName` there when you need the project name.
3. The project file body can override those defaults. The role and shared targets derive settings, assemble references and configure analyzers. Set `Configuration` and `ContinuousIntegrationBuild` on the command line or in directory props. The SDK uses their values before the project body to enable overflow checks outside Release and treat warnings as errors in CI. To change either setting in the project body, set `CheckForOverflowUnderflow` or `TreatWarningsAsErrors` directly.
4. `Src/Directory.Build.targets` can update or remove items and add build targets during the standard .NET SDK targets import. Set feature switches earlier, in props or the project body.

Use `SdkRole` conditions on property and item groups in `Src/Directory.Build.props`. Move any former `Locals/Directory.Build.*` and `Locals/BannedSymbols.txt` files to `Src/`. Merge existing files there. MSBuild loads the nearest directory file of each kind, so import parent settings explicitly if needed.

```xml
<Project>
  <PropertyGroup Condition="'$(SdkRole)' == 'Library'">
    <EnableConfigureAwaitFody>true</EnableConfigureAwaitFody>
  </PropertyGroup>
  <ItemGroup Condition="'$(SdkRole)' == 'Test'">
    <ProjectReference Include="$(RepositoryRoot)/Src/MyLibrary.TestHelpers/MyLibrary.TestHelpers.csproj" />
  </ItemGroup>
</Project>
```

## Names

A project file and its folder use a short working name, such as `Src/MyLibrary/MyLibrary.csproj`. The SDK adds the public prefix `Genbox.` to three values in every build:

| Value           | Result for `MyLibrary.csproj` |
|-----------------|-------------------------------|
| `AssemblyName`  | `Genbox.MyLibrary`            |
| `RootNamespace` | `Genbox.MyLibrary`            |
| `PackageId`     | `Genbox.MyLibrary`            |

Debug, Release, test, and package builds all produce the same assembly, so the tests run against the assembly that ships. Write `namespace Genbox.MyLibrary;` in the code. A project whose name already starts with the prefix keeps its name. `MyLibrary.Tests` becomes `Genbox.MyLibrary.Tests`, which is the name that the library grants access to its internals.

A benchmark project is the exception. Its assembly keeps the name of the project file, `MyLibrary.Benchmarks`, because BenchmarkDotNet finds the project by the name of the assembly. Its root namespace still gets the prefix.

Set `AssemblyNamePrefix` in `Src/Directory.Build.props` to change the prefix for the repository. Include the trailing dot, for example `Contoso.`. Set `<AssemblyNamePrefix />` there for no prefix. Adjust source namespaces and any explicit friend assemblies when changing it. An explicit `AssemblyName`, `RootNamespace`, or `PackageId` in repository props or a project wins over the prefix. Use `MSBuildProjectName` in local props when the naming defaults have yet to apply.

## Switches

Set these switches in repository props or the project body.

| Switch                        | Default                                                                 | Effect                                                                                                                                                                                                                                                                                                                                                                                                  |
|-------------------------------|-------------------------------------------------------------------------|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `IncludeAnalyzers`            | `true`                                                                  | Analyzer packages, the shared and role analyzer settings, and the banned API lists                                                                                                                                                                                                                                                                                                                      |
| `NuGetAudit`                  | `false`                                                                 | Check packages for known vulnerabilities during restore                                                                                                                                                                                                                                                                                                                                                 |
| `EnablePublicApiTracking`     | `true`                                                                  | Check API baselines of packaged Library projects from version 1. XML documentation and package validation are independent                                                                                                                                                                                                                                                                               |
| `IsPackable`                  | `true` in Library and SourceGenerator, and in Console with `PackAsTool` | Enables packing, package metadata defaults and the package README                                                                                                                                                                                                                                                                                                                                       |
| `IncludeMinVer`               | the value of `IsPackable`                                               | MinVer derives the version from Git history unless you set `MinVerVersionOverride`. The [shared validation workflow](https://github.com/Genbox/.github/blob/main/.github/workflows/shared-validate.yml) fetches full Git history and leaves version discovery to MinVer. Use one version tag per release commit, such as `1.2.3` or `1.2.3-rc.1`. Builder verifies that release packages match the tag. |
| `PackageReadmeSource`         | the repository `README.md` if present                                   | The README file to pack, relative to the project                                                                                                                                                                                                                                                                                                                                                        |
| `PackageReadmeFile`           | the source filename                                                     | Path of the README inside the package                                                                                                                                                                                                                                                                                                                                                                   |
| `EnableConfigureAwaitFody`    | `false`                                                                 | ConfigureAwait.Fody. See [Analyzers and Fody](#analyzers-and-fody)                                                                                                                                                                                                                                                                                                                                      |
| `IncludePolyfill`             | `false`                                                                 | `true` for all polyfills, or a list such as `Index;EmbeddedAttribute`, in Library and SourceGenerator. See [Polyfills](#polyfills)                                                                                                                                                                                                                                                                      |
| `IncludeJetBrainsAnnotations` | `false`                                                                 | JetBrains.Annotations as a private dependency in Library and SourceGenerator                                                                                                                                                                                                                                                                                                                            |
| `IncludeBaseProject`          | `true`                                                                  | Infer the sibling project reference in Test, Example and Benchmark                                                                                                                                                                                                                                                                                                                                      |
| `IncludeInternalsVisibleTo`   | `true`                                                                  | Add friend assemblies in Library, SourceGenerator, Console and Web                                                                                                                                                                                                                                                                                                                                      |
| `IncludeVerify`               | `false`                                                                 | Verify, its setup, and the check of its conventions in Test                                                                                                                                                                                                                                                                                                                                             |

## Package versions and project references

A project adds a package with `<PackageReference Include="..." Version="..." />`. The same reference replaces a package that the SDK adds, such as MinVer or an analyzer, so it can also change that package's version. To keep versions in one place, use NuGet's [central package management](https://learn.microsoft.com/en-us/nuget/consume-packages/central-package-management): a `Directory.Packages.props` in the repository root that sets `ManagePackageVersionsCentrally` to `true` and lists `<PackageVersion Include="..." Version="..." />`. The SDK then adds its own packages as `PackageVersion` items, and an entry of the repository wins. Refresh the affected lock files after a version change.

The SDK sets `PrivateAssets="all"` explicitly on each private dependency. BenchmarkDotNet uses normal NuGet asset flow. Your own `PackageReference` or `SdkPackageReference` keeps its declared asset settings, including when a `PackageReference` replaces an SDK reference.

Console, Web, Test, Example and Benchmark default to `net10.0` when both `TargetFramework` and `TargetFrameworks` are empty. Set either property to choose another target. Keep the framework explicit for libraries.

Test, Example and Benchmark infer a sibling reference by removing the final suffix from the project name. For example, `MyLibrary.Tests` references `../MyLibrary/MyLibrary.csproj` when it exists. To use a different sibling, set `IncludeBaseProject=false` and add a standard `ProjectReference`. The Library, SourceGenerator, Console and Web SDKs expose internals to the matching test and benchmark assemblies. Console and Web also expose them to the matching example assembly. A project's own package and project references win over the SDK's defaults.

## Analyzers and Fody

Each role package carries the shared analyzer configuration. Library, Test and Benchmark each include their own additional `.globalconfig` file.

The SDK enables shared and role analyzers by default. Use `Src/Directory.Build.props` for additional analyzer packages and `Src/.editorconfig` for diagnostic severities. Add repository bans in `Src/BannedSymbols.txt` using the [SDK banned API list](../Src/Core/BannedSymbols.txt) format. Local bans extend the SDK list.

The SDK adds `S6640` to `NoWarn` when a project sets `AllowUnsafeBlocks=true`. If any target is `netstandard`, the SDK suppresses `CA1510` to `CA1513` for every target unless `IncludePolyfill` is `true`. Shared guard clauses must compile on frameworks that lack `ArgumentNullException.ThrowIfNull` and related helpers.

The [Test analyzer configuration](../Src/Genbox.Sdk.Test/Sdk/Genbox.Sdk.Test.globalconfig) disables `CA1062` because xUnit supplies theory arguments. It disables `CA1515` because xUnit needs public test classes, collection definitions and constructor-injected fixtures. It also disables `CA5394` for non-cryptographic test inputs.

It disables `xUnit1016` so tests never make an internal type public, which would grow the public API of the library under test. A theory whose data uses internal types is `internal`, and so is its `MemberData` method: xUnit v3 reads non-public static methods. `MemberData` properties and fields must still be public, or the theory fails at run time.

Sonar skips `S2223` in xUnit projects, so Test uses `CA2211` to catch visible mutable static fields. Both `MA0040` and `xUnit1051` can report a missing cancellation token in a test. Keep both checks because `MA0040` also covers helper methods and `xUnit1051` catches an explicit `default(CancellationToken)` in a test method.

The Benchmark role disables `CA1515` for public benchmark types and `CA1062` so argument checks stay out of the measured code. It also disables `CA5394` and `S2245` for non-cryptographic benchmark data.

The [Benchmark analyzer configuration](../Src/Genbox.Sdk.Benchmark/Sdk/Genbox.Sdk.Benchmark.globalconfig) sets selected rules for static members, concrete collection return types, dictionary lookups, LINQ, repeated enumeration, array allocations, and string and span operations to `suggestion`. This keeps the advice visible in the IDE and lets CI build benchmarks that deliberately compare alternatives such as `array.Count()` and `array.Length` or `Append(value).AppendLine()` and `AppendLine(value)`. BenchmarkDotNet still validates benchmark declarations.

With `IncludeAnalyzers=true`, the .NET SDK controls when analyzers run. Set `IncludeAnalyzers=false` to omit the SDK analyzer packages and turn off analysis by default. Explicit `EnableNETAnalyzers`, `RunAnalyzersDuringBuild`, and `RunAnalyzersDuringLiveAnalysis` settings take precedence for their corresponding controls. To collect analyzer execution timings, build without incremental compilation and inspect the compiler timings in the binary log.

```powershell
dotnet build MyLibrary.slnx --no-incremental -p:ReportAnalyzer=true -bl:analyzers.binlog
```

The Library SDK treats a missing `ConfigureAwait` call as an error (`CA2007`). Use `ConfigureAwait(false)` by convention. The analyzer also accepts `ConfigureAwait(true)`.

Set `EnableConfigureAwaitFody=true` to let the SDK add Fody and ConfigureAwait.Fody and configure the weaver. The SDK configures the weaver to add `ConfigureAwait(false)` and suppresses CA2007 for Library projects. Providing `WeaverConfiguration` skips all of these defaults, including the package references.

## Polyfills

Polyfills supply compiler support types and APIs that a target framework lacks. They are internal, are off by default, and remain enabled when shared analyzers are disabled. Set `IncludePolyfill=true` in a Library or SourceGenerator project to add every missing one, or list the ones to add:

```xml
<IncludePolyfill>Index;EmbeddedAttribute</IncludePolyfill>
```

| Value               | Adds                                                                                             |
|---------------------|--------------------------------------------------------------------------------------------------|
| `Index`             | `System.Index`, for `values[^1]` in code shared with targets such as `netstandard2.0`            |
| `EmbeddedAttribute` | `Microsoft.CodeAnalysis.EmbeddedAttribute`, for `[Embedded]` in targets such as `netstandard2.0` |
| A documentation ID  | The matching API, such as `T:System.Runtime.CompilerServices.IsExternalInit`                     |

ReSharper and Rider suggest `values[^1]` when any target has `System.Index`, so a library that also targets `netstandard2.0` needs `Index` to accept the suggestion. A documentation ID adds only the APIs that start with it. List the types it depends on too. The compiler hides types marked `[Embedded]` from other assemblies, even friend assemblies. Every polyfill type has this mark, and the attribute comes with any of them. Remove local copies of the types you select. An unknown name fails the build.

## Tests and reports

Test projects use xUnit v3 on the Microsoft Testing Platform runner. Direct `dotnet test` builds use the project's normal analyzer settings. Builder normally restores, builds and runs a test project in one `dotnet test --project` invocation, including in CI. It uses a separate build when a test project needs the first clean build of the run. See [Builder](Builder.md) for the selection rules. To run tests concurrently within a class, add `[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.All)]` to a C# file in the test project. Use this only when tests can safely share state.

GitHub Actions sets the CI default automatically. Use `-p:ContinuousIntegrationBuild=false` to opt out. CI builds (`ContinuousIntegrationBuild=true`) treat warnings as errors. Builder requests TRX reports for every test run. Add `--coverage` to `test` or `pack` to collect Cobertura files and render HTML and Markdown in the same run.

The default collector excludes test assemblies, code marked with `GeneratedCodeAttribute`, sources under `obj/`, and files ending in `.g.cs`, `.g.i.cs`, or `.generated.cs`. To customize coverage, place a `testconfig.json` in the test project directory. It replaces the SDK filters. Leave collection and report options to Builder. See the [default test configuration](../Src/Genbox.Sdk.Test/Sdk/testconfig.json).

Builder renders TRX results, annotates failed tests on GitHub Actions and produces an HTML coverage report from the Cobertura files. [Tests and coverage](Builder.md#tests-and-coverage)

Verify is opt-in. Set `IncludeVerify=true` in a test project that has snapshots. The Test role then compiles two things into the project: a module initializer that turns off external diff tools, so a failed snapshot shows a compact text diff, and a test that checks the Git and editor rules Verify needs. Commit approved `*.verified.*` snapshots. The shared Git rules normalize text snapshots and ignore received files.

Verify 33 and later require a declaration under the [Verify maintenance fee](https://github.com/VerifyTests/Verify/blob/main/docs/maintenance-fee.md). The SDK defaults to `Verify_SponsorshipExemption=OpenSource` for open source projects without revenue. This applies to Test projects with `IncludeVerify=true` and to any project in any role with a direct `PackageReference` to `Verify` or a `Verify.*` package, so such projects need no declaration of their own. The SDK applies this default before `BeforeBuild` only if no status was declared, including in `Directory.Build.targets` or `Src/Directory.Build.targets`. To keep this exemption and override only its end month, set `Verify_SponsorshipExemptionUntil` to a `yyyy-MM` value at most 12 months ahead. `Scripts/Update-Versions.ps1` reads the default end month from `_GenboxDefaultVerifyExemption` and warns before it expires.

Projects that do not qualify for the exemption can declare their own status in the project file. For example, a GitHub sponsor can set the account name.

```xml
<PropertyGroup>
  <Verify_GitHubSponsorAccount>your-github-account</Verify_GitHubSponsorAccount>
</PropertyGroup>
```

## C# source generators

Create a solution with `dotnet new genbox-generator -n Greetings`. It includes an incremental generator, an example and xUnit v3 tests that call the generated code. Pass `--benchmarks true` to add benchmarks for the generated code.

The managed `global.json` already pins `Genbox.Sdk.SourceGenerator`. The generator project can be as small as this.

```xml
<Project Sdk="Genbox.Sdk.SourceGenerator">
  <PropertyGroup>
    <Description>Generates a greeting helper for C# projects.</Description>
    <PackageTags>roslyn;source-generator;greetings</PackageTags>
  </PropertyGroup>
</Project>
```

The generator must target `netstandard2.0` so both .NET Framework and modern .NET compiler hosts can load it. Omit `TargetFramework` to use that default. Build and pack reject other frameworks and any nonempty `TargetFrameworks` list, even one containing only `netstandard2.0`. Consuming projects can still target multiple frameworks.

The role sets `IsRoslynComponent` and `EnforceExtendedAnalyzerRules` and references `Microsoft.CodeAnalysis.CSharp` privately. The default compiler reference stays at 4.14.0 for Visual Studio 2022 17.14 compatibility. `Scripts/Update-Versions.ps1` skips this reference because older compiler hosts reject generators built against newer Roslyn APIs (CS9057). With analyzers enabled, the role also adds `Microsoft.CodeAnalysis.Analyzers`.

Set shared generator properties in `Src/Directory.Build.props` with `Condition="'$(SdkRole)' == 'SourceGenerator'"`, and override the compiler version there with a `PackageReference` or in a central `Directory.Packages.props`.

Add this item to a consuming Genbox project to run the generator when compiling it.

```xml
<ItemGroup>
  <ProjectReference Include="../Greetings/Greetings.csproj"
                    OutputItemType="Analyzer" ReferenceOutputAssembly="false" PrivateAssets="all" />
</ItemGroup>
```

This explicit reference takes precedence over an inferred sibling reference. The compiler loads the generator as an analyzer and keeps it out of the application's assembly references. Tests that instantiate the generator in a Roslyn driver can use a regular project reference and reference `Microsoft.CodeAnalysis.CSharp` themselves.

Packaging puts the generator DLL and its adjacent PDB, when present, in `analyzers/dotnet/cs`. This includes packing an existing build with `--no-build`. `DevelopmentDependency` and `SuppressDependenciesWhenPacking` default to `true`, and `IncludeBuildOutput` defaults to `false`. A generator used only inside a solution can set `IsPackable=false`. Library API baselines and symbol requirements do not apply to the generator starter.

For extra dependencies used by the generator at compile time, explicitly pack the required assemblies alongside it. Avoid copying all of `@(ReferenceCopyLocalPaths)` because this can include compiler assemblies. Remove any existing entry that packages `$(TargetPath)` as an analyzer. The SDK already includes that file.

If the package also exposes an assembly of public attributes, set `DevelopmentDependency=false` and pack that companion DLL under `lib/<framework>/`. Leave `IncludeBuildOutput=false` so the generator itself stays out of `lib/`. By default, `SuppressDependenciesWhenPacking` follows `DevelopmentDependency`, so NuGet keeps the framework dependency group for the companion DLL. See the [Roslyn packaging examples](https://github.com/dotnet/roslyn/blob/main/docs/features/source-generators.cookbook.md#package-a-generator-as-a-nuget-package).

## Native AOT compatibility

Libraries can declare Native AOT compatibility after validating that their implementation and dependency graph support it. Limit the declaration to the applicable targets in a multi-targeted project.

```xml
<PropertyGroup Condition="'$(TargetFramework)' != '' AND $([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net8.0'))">
  <IsAotCompatible>true</IsAotCompatible>
</PropertyGroup>
```

The .NET SDK enables AOT, trimming, and single-file analysis for the compatible targets. Normal analyzed builds report issues for the declared targets. [Native AOT compatibility analysis](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/#aot-compatibility-analyzers)

## Public API and package compatibility

The Library SDK generates XML documentation on all targets by default. A packaged library at version 1.0.0 or later requires comments for public APIs and documentation for all parameters. The version comes from Git tags through MinVer, or from `Version` when MinVer is off. A library with `IsPackable=false`, such as a helper that tests and benchmarks share, has neither this rule nor the public API baseline. The editor suppresses those completeness diagnostics because it does not calculate the MinVer version during design-time builds.

The public API declaration analyzer requires baseline files from major version 1 onward, including prereleases. [Update-PublicApi.ps1](../Scripts/Update-PublicApi.ps1) creates and regenerates them. Run it from the root of the repository, with a checkout of Genbox/Sdk beside it. It also works before the 1.0 tag exists:

```powershell
../Sdk/Scripts/Update-PublicApi.ps1 -Name MyLibrary
../Sdk/Scripts/Update-PublicApi.ps1
```

The first command creates the files of a library. The second regenerates every library that has them, and removes stale entries (`RS0017`). The script keeps the shipped files. When a release removes a shipped API, add its entry to the unshipped file with the prefix `*REMOVED*`, which the script also keeps. Review the changes, commit the files and move released declarations to the shipped file at release.

Without the script, reset the unshipped file to `#nullable enable` and run `dotnet format analyzers <project> --diagnostics RS0016 --include-generated`. For framework-specific APIs, maintain a separate pair per framework as analyzer `AdditionalFiles`. The script records the shared API first and the difference in the files of each framework.

Editor tracking starts when the files exist. The SDK omits this analyzer when `EnablePublicApiTracking=false` or `IncludeAnalyzers=false`. XML documentation checks still apply. [Public API tracking targets](../Src/Genbox.Sdk.Library/Sdk/Sdk.targets)

The Library SDK generates reference assemblies by default. Set `ProduceReferenceAssembly=false` in `Src/Directory.Build.props` or the project file to disable them.

Package validation checks assembly compatibility independently of analyzers. A newer compatible framework can add public APIs, including interfaces that the runtime adds to enums such as `ISpanFormattable` on .NET 8 and later. Removing a type, member or implemented interface still fails validation. The Library SDK checks parameter names for callers using named arguments. Set `ApiCompatEnableRuleCannotChangeParameterName=false` to opt out.

Set `EnableStrictModeForCompatibleFrameworksInPackage=true` to require equivalent public APIs across compatible frameworks. Strict mode can report CP0008 for the runtime-provided enum interfaces. Review any necessary suppressions in the project's `CompatibilitySuppressions.xml`. Remove obsolete enum suppressions when switching back to compatibility mode.

Once a stable package is available, set a published version as the comparison baseline in the project or `Src/Directory.Build.props`.

```xml
<PropertyGroup Condition="'$(MSBuildProjectName)' == 'MyLibrary'">
  <PackageValidationBaselineName>Genbox.MyLibrary</PackageValidationBaselineName>
  <PackageValidationBaselineVersion>1.0.0</PackageValidationBaselineVersion>
</PropertyGroup>
```

Use the package ID with its prefix. Restore after changing the baseline, then pack. Baseline validation permits compatible additions by default. For an intentional breaking change, generate a compatibility suppression file with `-p:ApiCompatGenerateSuppressionFile=true`, review the entries, and commit only the justified suppressions. [Baseline package validation](https://learn.microsoft.com/en-us/dotnet/fundamentals/apicompat/package-validation/baseline-version-validator)

Packaged projects automatically include the repository `README.md` when it exists. Use `PackageReadmeSource` to select another file and `PackageReadmeFile` to set its path inside the package. Replace any manually packed README item with these properties to avoid duplicate entries. Source paths are relative to the project directory. Use `$(MSBuildThisFileDirectory)` in local props to anchor paths there. `RepositoryUrl` supplies the default `PackageProjectUrl`.

The SDK sets package metadata defaults. `Authors` is `Ian Qvist`. `Copyright` is `Copyright <current year>, by <Authors>. All rights reserved.` The license is `MIT`, unless the project sets `PackageLicenseExpression` or `PackageLicenseFile`. The repository URL is the Git remote `origin` (through `PublishRepositoryUrl`), and `PackageProjectUrl` is the same address without `.git`. Override any of them in `Src/Directory.Build.props` or the project.

Set `Description` and `PackageTags` in each packaged project. An explicit `PackageDescription` takes precedence over `Description`. Run `dotnet Build.cs -- pack --validate-release` to [check the packaged metadata](Builder.md#release-metadata). Builder rejects empty or placeholder descriptions and tags, incomplete tag lists and invalid or placeholder package IDs. When Builder packs, the SDK gives each project its own staging directory. Standard solution imports remain in effect. Builder asks the SDK to record the restore graph path for each package and [checks project dependencies against the staged packages](Builder.md#several-projects-and-packages). Each project that produces a NuGet package must use a current Genbox SDK role. Direct `dotnet pack` skips these Builder checks. A project that should never be packed sets `IsPackable=false`.

The starter also declares its expected package ID in `Build.cs`. When changing `PackageId` or `AssemblyNamePrefix`, update [the package declaration](Builder.md#per-package-policies) to match. Use `Package.Library` or `Package.PrivateLibrary` for libraries, `Package.SourceGenerator` for source generators and `Package.Tool` for .NET tools.

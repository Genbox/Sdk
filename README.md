# Genbox.Sdk

[![NuGet](https://img.shields.io/nuget/v/Genbox.Sdk.Templates.svg?style=flat-square&label=nuget)](https://www.nuget.org/packages/Genbox.Sdk.Templates/)
[![License](https://img.shields.io/github/license/Genbox/Sdk)](https://github.com/Genbox/Sdk/blob/main/LICENSE.txt)

Genbox.Sdk is the baseline for Genbox repositories. It has three parts that share one version:

| Part | Package | Purpose |
| --- | --- | --- |
| [Project SDKs](Src/Sdk.Readme.md) | `Genbox.Sdk.Library`, `.SourceGenerator`, `.Console`, `.Web`, `.Test`, `.Benchmark`, `.Example` | Compiler settings, analyzers, naming, packaging, and test setup for each kind of project |
| [Builder](Docs/Builder.md) | `Genbox.Sdk.Builder`, `Genbox.Sdk.Build` | Builds, tests, packs, and benchmarks a repository from the C# settings in its `Build.cs`, and updates the repository to a newer SDK release |
| [Templates](Src/Genbox.Sdk.Templates/README.md) | `Genbox.Sdk.Templates` | `dotnet new` starters for libraries, C# source generators, console apps and web apps |

The packages are public on NuGet.org and need no sign-in. [Package feed](Docs/Repository-Updates.md#package-feed)

```powershell
dotnet new install Genbox.Sdk.Templates
dotnet new genbox-library -n MyLibrary
cd MyLibrary
dotnet Build.cs -- test
```

## Guides

| Topic | Guide |
| --- | --- |
| Template options | [Templates](Src/Genbox.Sdk.Templates/README.md) |
| Creating, testing and packaging Roslyn generators | [C# source generators](Docs/Project-Configuration.md#c-source-generators) |
| Roles, names, switches, analyzers, tests, and package settings | [Project configuration](Docs/Project-Configuration.md) |
| The Builder actions, `Build.cs`, and reports | [Builder](Docs/Builder.md) |
| The package feed and SDK updates | [Adopt and update Genbox.Sdk](Docs/Repository-Updates.md) |
| CI and NuGet releases on GitHub | [The shared workflows](https://github.com/Genbox/.github/blob/main/.github/workflows/README.md) |

## Work on Genbox.Sdk

The repository builds itself. Its `Build.cs` references the Builder project of the checkout, so `dotnet Build.cs` compiles Builder from source and runs it, and its projects import the role SDKs from the checkout.

```powershell
dotnet Build.cs -- test --configuration Debug
dotnet Build.cs -- test --group integration
./Scripts/Test-Templates.ps1
./Scripts/Pack-Local.ps1 -Repository ../Other
./Scripts/Update-Versions.ps1 -WhatIf
./Scripts/Update-PublicApi.ps1 -Repository ../Other
```

`test` runs two test projects. `Genbox.Sdk.Builder.Tests` covers Builder. The root `.editorconfig`, `.gitignore`, and `.gitattributes` hold the shared rules that `update` and the templates ship, so edit the rules there. `Genbox.Sdk.Roles.Tests` evaluates small projects against the SDK files of the checkout and checks names, switch defaults, package references, and the version 1 rules. Run `dotnet Build.cs -- test --group integration` for the fixture builds, solution packing, module publishing and PowerShell smoke tests in `Genbox.Sdk.IntegrationTests`. CI runs this group on Linux and Windows with TRX reporting only to avoid instrumenting compiler and PowerShell subprocesses. Direct `dotnet test --solution Genbox.Sdk.slnx` includes all three projects.

`Test-Templates.ps1` packs every package, creates a repository from each template in a temporary directory, and tests validation, packing, coverage, release checks, and `update`. It uses a temporary SDK artifacts directory, NuGet cache and template hive. The checkout keeps its existing build and restore outputs. The cases are in [Scripts/TemplateTests](Scripts/TemplateTests). Each group of cases generates its own repositories, and the groups run in parallel. CI runs it on Linux and Windows.

`Pack-Local.ps1` creates a unique local prerelease and can point another repository at it. Builder restores the selected solution on its next build. [Testing a local build](Docs/Repository-Updates.md#a-build-that-is-not-released)

`Update-Versions.ps1` sets the NuGet packages in the SDK targets, Builder's package references, the YamlDotNet version of the template tests, and the GitHub actions in every workflow to their latest stable release, and refreshes the lock files. `-WhatIf` lists the updates without changing a file. Run `dotnet Build.cs -- test` and `./Scripts/Test-Templates.ps1` afterwards, since a new major version can need changes in the SDK.

`Update-PublicApi.ps1` regenerates the public API files of another repository. [Public API baselines](Docs/Project-Configuration.md#public-api-and-package-compatibility)

Builder and the templates embed the root `global.json`. `Genbox.Sdk.Builder.Tests` checks that its `msbuild-sdks` versions match `GenboxSdkVersion`. To override a version manually, supply `-p:GenboxSdkPins` with the absolute path to the matching JSON file for both build and pack.

`Src/Sdk.Package.props` holds the one version of the SDKs, Builder, and the templates. To release, set `GenboxSdkVersion`, update the eight `msbuild-sdks` values in the root `global.json` to match, merge, and push a matching `x.y.z` tag without a `v` prefix, for example `0.1.2`. The [release workflow](.github/workflows/sdk-release.yml) runs CI, publishes the tested packages to NuGet.org with trusted publishing, and creates the GitHub release. A tag with a prerelease label, such as `0.2.0-beta.1`, creates a prerelease.

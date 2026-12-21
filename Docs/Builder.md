# Genbox.Sdk.Builder

Builder builds, tests, packs, and benchmarks a repository, and [updates it](https://github.com/Genbox/Sdk/blob/main/Docs/Repository-Updates.md#update-to-a-newer-release) to a newer Genbox.Sdk release. The repository lists its projects in a `Build.cs` at its root and runs that file with `dotnet Build.cs`. This is a .NET 10 [file-based app](https://learn.microsoft.com/dotnet/core/sdk/file-based-apps), so it needs no tool restore or launcher script, and the editor completes and checks the configuration.

`Build.cs` starts with `#:sdk Genbox.Sdk.Build`, which references the Builder of the same version. The managed `global.json` pins that version together with the role SDKs. `Build.cs` compiles apart from the repository's `Directory.Build` files, `Directory.Packages.props`, and `.editorconfig`, so a rule for the projects never breaks the build script.

## Commands

```powershell
dotnet Build.cs -- test
dotnet Build.cs -- test --configuration Debug
dotnet Build.cs -- build --binlog
dotnet Build.cs -- pack --validate-release --expected-version 1.2.3
dotnet Build.cs -- benchmark --name parsing
dotnet Build.cs -- build --property DefineConstants=TRACE
dotnet Build.cs -- update
```

Everything after `--` goes to Builder. The first argument is the action, and the default is `test`. The commands work from any directory of the repository. On Linux and macOS, `chmod +x Build.cs` lets you run `./Build.cs -- test`.

| Action      | Does                                                                                                              |
|-------------|-------------------------------------------------------------------------------------------------------------------|
| `build`     | Restores and builds the selected solutions                                                                        |
| `test`      | Builds the solutions and runs the default tests. With `--name` or `--group`, builds and runs only those tests     |
| `pack`      | Builds and tests, then packs the assemblies it built and tested and the [PowerShell modules](#powershell-modules) |
| `benchmark` | Runs the benchmark actions                                                                                        |
| `list`      | Lists the configured actions and test groups                                                                      |
| `update`    | Previews the changes for this Builder release. Add `--apply` to write them                                        |

| Option                         | Effect                                                                                                                              |
|--------------------------------|-------------------------------------------------------------------------------------------------------------------------------------|
| `--name <name>`                | Selects matching actions. A named pack still builds every solution and runs all default tests                                       |
| `--group <group>`              | Selects an opt-in group for `test` or `list`. Add `--name` to narrow a test run                                                     |
| `--configuration <name>`       | The MSBuild configuration. The default is `Release`                                                                                 |
| `--property Name=Value`        | Sets an MSBuild property for this run. Repeat for additional properties                                                             |
| `--output <directory>`         | The output directory, relative to `Build.cs`. The default is `artifacts/build/<configuration>` with the configuration in lower case |
| `--binlog`                     | Saves MSBuild binary logs under `logs/` in the output directory. They can contain environment variables                             |
| `--coverage`                   | Collects Cobertura and renders HTML and Markdown during `test` or `pack`                                                            |
| `--continuous-integration`     | Locks restores and sets `ContinuousIntegrationBuild`, which makes warnings errors. The shared workflows pass it                     |
| `--validate-release`           | Enforces the [release checks](#packages-and-release-checks) for `pack`                                                              |
| `--expected-version <version>` | Requires this version for NuGet packages and PowerShell modules                                                                     |
| `--apply`                      | Writes the files reported by `update` after checking them for uncommitted changes                                                   |

Run `dotnet Build.cs -- --help` for the options of each action.

## Configuration

```csharp
#!/usr/bin/env dotnet
#:sdk Genbox.Sdk.Build

return BuilderHost.Run(args,
[
    new Solution("MyLibrary.slnx", Package.Library("Genbox.MyLibrary")),
    new Test("MyLibrary.Tests"),
    new Benchmark("MyLibrary.Benchmarks")
    {
        Name = "parsing",
        Filter = ["*Parser*", "*Serializer*"]
    }
]);
```

| Action             | Input                                                                                | Other properties                     |
|--------------------|--------------------------------------------------------------------------------------|--------------------------------------|
| `Solution`         | One `.slnx` path followed by the [packages](#per-package-policies) to expect, if any | None                                 |
| `Test`             | A test project                                                                       | `Group`                              |
| `Benchmark`        | A benchmark project                                                                  | `Name`, `Filter`                     |
| `PowerShellModule` | A module manifest (`.psd1`) in the folder of the module                              | `Framework`, `Projects`, `SmokeTest` |

A project name such as `MyLibrary.Tests` stands for `Src/MyLibrary.Tests/MyLibrary.Tests.csproj`. Use a path such as `checks/Smoke.csproj` for other layouts. Paths are relative to `Build.cs`, which must be next to `.git` for the checks that read the repository.

`--name` takes the file name of the solution, project or manifest without its extension, or the `Name` of a benchmark. Names must be unique within each kind of action. Give a benchmark a `Name` to run different filters against the same project.

Put permanent MSBuild settings in `Directory.Build.props` or `Src/Directory.Build.props`, not in `Build.cs`.

### Several projects and packages

```csharp
return BuilderHost.Run(args,
[
    new Solution("MyLibrary.slnx",
        Package.Library("Genbox.MyLibrary"),
        Package.Library("Genbox.MyLibrary.Extras")),
    new Solution("Tools/Utilities.slnx", Package.Tool("Genbox.Utilities")),
    new Solution("Samples.slnx"),
    new Test("*.Tests")
]);
```

`pack` builds all three solutions, runs the default tests, and packs MyLibrary and Utilities. `pack --name Utilities` does the same but packs only Utilities. A named pack must include every project that its packages depend on.

Use `*` in the name of a test or benchmark project to match any number of characters. It matches the direct children of `Src` whose project has the name of its folder, and becomes one action per project.

A solution packs the projects that its configuration enables. Library and SourceGenerator projects are packable by default, so set `IsPackable=false` on internal helpers. A console application opts in with `PackAsTool=true`. When solutions share a project, enable it for packing in only one of them.

## Builds

Local builds are incremental, and NuGet updates `packages.lock.json` when dependencies change. Commit the changed lock files. With `--continuous-integration`, or when the environment sets `GITHUB_ACTIONS` or `CI`, a dependency change that needs a new lock file fails the restore instead, and the first build is a clean one. Run `dotnet Build.cs -- test --continuous-integration` to reproduce that locally.

A checkout runs one build at a time, because the `bin` and `obj` directories are shared. Use separate checkouts for parallel builds.

## Tests and coverage

Tests use xUnit v3 with Microsoft Testing Platform. Each test action writes its TRX report to its own folder under `TestResults` in the output directory, and an action without a report fails the run.

`--coverage` combines the Cobertura files of the selected tests into `coverage/index.html` in the output directory and adds a summary to the build report. If tests fail, Builder still renders the available coverage.

### Opt-in test groups

Put tests that use a live provider or Docker in separate xUnit projects, and give each such action a `Group`.

```csharp
return BuilderHost.Run(args,
[
    new Solution("Storage.slnx"),
    new Test("Storage.Tests"),
    new Test("Storage.Aws.Tests") { Group = "live" },
    new Test("Storage.Container.Tests") { Group = "docker" }
]);
```

`test` and `pack` run only the tests without a group. `test --group live` runs that group and writes to `groups/live/` in the output directory, so it keeps the results of the default tests. A project cannot belong to two groups, also not through a wildcard. A direct `dotnet test` ignores groups and can run every test project.

## Benchmarks

`Filter` selects the cases that match any of its patterns, and the default is every case. The results go to `benchmarks/<name>/` in the output directory. A run without measurements fails.

## Packages and release checks

`pack` writes the NuGet packages to `packages/` and the [PowerShell modules](#powershell-modules) to `powershell/` in the output directory. It checks the complete set first, so a failed pack leaves the previous output alone. Builder marks these folders with a `.genbox-pack` file, replaces them as a whole, and refuses to replace a folder without that file.

Every project that produces a package must use a current Genbox SDK role. When a package depends on another project, that project must be packed in the same run with a version in the accepted range. Otherwise, use a `PackageReference`, or `PrivateAssets="all"` if consumers do not need the dependency. Plain `dotnet pack` skips all of these checks.

Builder publishes nothing. The [publish action](https://github.com/Genbox/.github/blob/main/.github/workflows/README.md#publish-a-nuget-release) of the release workflow pushes the packages that the validation job packed.

### Per-package policies

Declare the NuGet IDs that each solution produces. Builder rejects missing and unexpected packages.

| Declaration                                   | Matching `.snupkg` | Release checks                                            |
|-----------------------------------------------|--------------------|-----------------------------------------------------------|
| `Package.Library("Genbox.Core")`              | Required           | Metadata, optimization, XML documentation and Source Link |
| `Package.PrivateLibrary("Genbox.Internal")`   | Required           | Metadata, optimization and XML documentation              |
| `Package.SourceGenerator("Genbox.Generator")` | Optional           | Metadata and optimization                                 |
| `Package.Tool("Genbox.Cli")`                  | Optional           | Metadata and optimization                                 |

Choose `PrivateLibrary` when the sources are not public, because the Source Link check downloads them.

### Release metadata

`--validate-release` runs the checks above with [Meziantou.Framework.NuGetPackageValidation](https://github.com/meziantou/Meziantou.Framework/tree/main/src/Meziantou.Framework.NuGetPackageValidation). It also rejects a package ID, description or tags that are empty or start with a placeholder such as `TODO`, and .NET's default `Package Description`.

With a `Package.Library`, the source files must be committed. Outside CI, the commit must also be on a remote branch.

A packaged library at version 1 or later needs [public API baseline files](https://github.com/Genbox/Sdk/blob/main/Docs/Project-Configuration.md#public-api-and-package-compatibility).

## PowerShell modules

A `PowerShellModule` action publishes the `Projects` into the `lib/` folder of a module, adds the files in the folder of the manifest, and packs the result for the PowerShell Gallery. It needs `pwsh` 7.5 or later, or 7.4 with `Microsoft.PowerShell.PSResourceGet` 1.1 or later.

```csharp
new PowerShellModule("Misc/PowerShell/Genbox.MyLibrary/Genbox.MyLibrary.psd1")
{
    Projects = ["MyLibrary.Cli"],
    SmokeTest = "Misc/PowerShell/Test-Module.ps1"
}
```

List only the projects whose publish output the module needs. If `MyLibrary.Cli` already publishes `MyLibrary.dll`, the CLI project is enough. Set `Framework` for multi-target projects. When two projects publish the same file, its contents must match.

- The manifest has `ModuleVersion = '0.0.0'`, an `Author`, a `Description`, and a `PrivateData.PSData` hashtable without a `Prerelease` entry. Builder sets the version and the prerelease label in the packed copy, which it saves as UTF-8.
- The folder has no `lib/` folder, because Builder owns it. Files that Git ignores stay out of the module.
- `--validate-release` also requires a committed module folder, and `GUID`, `ProjectUri`, `LicenseUri` and `Tags` in the manifest without any `TODO`.

The version comes from the published assemblies. All `Projects`, their NuGet packages in the same run, and `--expected-version` must agree on it. A prerelease label holds only letters and digits, so `1.2.3-alpha.0.5` becomes `1.2.3-alpha05`, and `1.2.3-0.1` becomes `1.2.3-pre01`. These labels are neither unique nor ordered, so publish only release versions.

Builder imports the packed module in a new session, compares its exports with the manifest, and runs the `SmokeTest` script. The script fails the pack by throwing an error or leaving a nonzero `$LASTEXITCODE`. Call a command of the module there, because a module can load its assemblies on first use.

`powershell/packages/` holds the packages, and `powershell/modules/<Name>/` holds a copy to try locally:

```powershell
dotnet Build.cs -- pack --name Genbox.MyLibrary
Import-Module ./artifacts/build/release/powershell/modules/Genbox.MyLibrary/Genbox.MyLibrary.psd1
```

## Reports

Builder writes a Markdown report to stdout with the stages, errors, failed tests, packages, modules, coverage, and benchmarks. Tool and build logs go to stderr. They include every command with its arguments, so pass no secret as a property. On GitHub Actions, failed tests also become annotations.

```yaml
- name: Build and test
  shell: pwsh
  run: dotnet Build.cs -- test --continuous-integration | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY
```

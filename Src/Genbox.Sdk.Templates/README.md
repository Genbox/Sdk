# Genbox.Sdk.Templates

Starter repositories for projects that use the [Genbox.Sdk](https://github.com/Genbox/Sdk) project SDKs and Builder.

The packages are on NuGet.org and need no sign-in.

```powershell
dotnet new install Genbox.Sdk.Templates
dotnet new genbox-library -n MyLibrary
dotnet new genbox-generator -n MyGenerator
dotnet new genbox-app -n MyTool
dotnet new genbox-app -n MyApi --web
```

| Template           | Creates                                                                                                      |
|--------------------|--------------------------------------------------------------------------------------------------------------|
| `genbox-library`   | A .NET Standard 2.0 library with .NET 10 tests, examples, benchmarks, packaging, and workflows               |
| `genbox-generator` | A C# incremental source generator for .NET Standard 2.0 with tests, examples, NuGet packaging, and workflows |
| `genbox-app`       | A .NET 10 console app, or with `--web` an ASP.NET Core app. Features are added on request                    |

The generated `Build.cs` includes a `Solution` action. Add one for each additional `.slnx` file. Tests and benchmarks use project names that resolve to `Src/<name>/<name>.csproj`. Only the `pack` command creates packages. The Console, Web, Test, Example and Benchmark roles default to `net10.0`.

Every starter has a solution, a `global.json` that pins the .NET SDK and all eight Genbox SDKs, a `nuget.config` that takes every package from nuget.org, a `Build.cs` that configures Builder, the shared `.editorconfig`, `.gitignore`, and `.gitattributes`, and the shared Rider and ReSharper settings. It has no `Src/Directory.Build.props` and no `Directory.Packages.props`. The SDK supplies the author, copyright, repository URL, and package versions.

Pass the short name to `-n`. Files, folders, and the solution use it as given, and the SDK adds `Genbox.` to the assembly, the namespace, and the package ID: `-n MyLibrary` creates `Src/MyLibrary/MyLibrary.csproj`, which builds `Genbox.MyLibrary`. [Names](https://github.com/Genbox/Sdk/blob/main/Docs/Project-Configuration.md#names)

## Options

`genbox-library` includes every feature. `genbox-generator` leaves benchmarks off by default. `genbox-app` starts with the application alone. Set a feature to `true` to include it or `false` to omit it.

| Option         | Adds                                                                                                                 |
|----------------|----------------------------------------------------------------------------------------------------------------------|
| `--tests`      | An xUnit test project. Run `dotnet Build.cs -- test --coverage` to generate HTML and Markdown reports                |
| `--examples`   | A runnable example project                                                                                           |
| `--benchmarks` | A BenchmarkDotNet project and the benchmark action                                                                   |
| `--web`        | `genbox-app` only. Creates an ASP.NET Core app instead of a console app                                              |
| `--pack`       | NuGet packaging and the expected package ID. A console app becomes a .NET tool. `genbox-app` ignores it with `--web` |
| `--workflows`  | The GitHub workflow for CI, and the one for the NuGet release with `--pack`                                          |

```powershell
dotnet new genbox-library -n MyLibrary --benchmarks false
dotnet new genbox-generator -n MyGenerator --benchmarks true
dotnet new genbox-app -n MyTool --tests true --pack true
```

Every template also takes these options:

| Option         | Sets                                                                                          |
|----------------|-----------------------------------------------------------------------------------------------|
| `--sdk-source` | A feed URL or an absolute folder with a local build of the SDK packages, instead of nuget.org |
| `--no-restore` | Creates the files without restoring. Run `dotnet restore` in the repository later             |

The template package version determines all SDK pins. Install the matching template package to change versions. Every starter copies the same packaged `global.json` byte for byte. It pins `Genbox.Sdk.Build` and all seven role SDKs, so you can add projects without changing SDK pins. `dotnet Build.cs -- update --apply` replaces this file byte for byte, including the .NET SDK settings and test runner.

Creation restores the solution and writes its NuGet lock files. To try a local build of the SDK, pass its package directory as `--sdk-source`. [A build that is not released](https://github.com/Genbox/Sdk/blob/main/Docs/Repository-Updates.md#a-build-that-is-not-released)

## Source generators

`genbox-generator` creates a `GreetingGenerator` that emits `Greeting.g.cs`. Each .NET 10 consumer compiles the generated class and calls `Greeting.Create("Ada")`. For example, the test project uses this reference to load the generator during compilation.

```xml
<ItemGroup>
  <ProjectReference Include="../MyGenerator/MyGenerator.csproj"
                    OutputItemType="Analyzer" ReferenceOutputAssembly="false" PrivateAssets="all" />
</ItemGroup>
```

Run `dotnet Build.cs -- test` to check the generated code. Run `dotnet Build.cs -- pack` to package the generator and its PDB under `analyzers/dotnet/cs`.

## GitHub workflows

`--workflows` adds `ci.yml`, which builds and tests the Debug and Release configurations. With `--pack`, `nuget-publish.yml` runs the same validation with the release checks on a version tag and publishes through NuGet trusted publishing from the `nuget` environment. See [Publish a NuGet release](https://github.com/Genbox/.github/blob/main/.github/workflows/README.md#publish-a-nuget-release) for the environment and the policy. Delete that file in a repository that does not publish.

The workflows call the [shared workflows and actions](https://github.com/Genbox/.github/tree/main/.github/workflows) in Genbox/.github at the commit of their newest release, pinned by SHA with the version as a comment. The repository's workflows hold the triggers, permissions, and release identity.

## After creation

Build and test the new repository:

```powershell
git init
dotnet Build.cs -- test --configuration Debug
```

Set `Description` and `PackageTags` before the first release. Release checks reject placeholders. Update `Packages` on the corresponding `Solution` in `Build.cs` whenever you rename or add packages. Each declaration selects the checks for that package. Override `Authors`, `Copyright`, or `RepositoryUrl` in `Src/Directory.Build.props` when the SDK defaults do not fit.

When updating shared workflows, keep the full commit SHA and version comment together. Check the workflow inputs against that revision and update Builder at the same time if the shared commands changed.

To move the repository to a newer SDK release later, update Builder and let it update the rest. [Adopt and update Genbox.Sdk](https://github.com/Genbox/Sdk/blob/main/Docs/Repository-Updates.md)

Run `dotnet new genbox-library --help` for every option of a template.

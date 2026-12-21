# Adopt and update Genbox.Sdk

## New repositories

Install the starter package from NuGet.org and create the repository. [Templates](../Src/Genbox.Sdk.Templates/README.md)

```powershell
dotnet new install Genbox.Sdk.Templates
dotnet new genbox-library -n MyLibrary
```

Creation restores the solution and writes its lock files. The first `dotnet Build.cs` restores Builder. The roles enable static graph restore and leave the optional fallback and library pack folders to the .NET SDK. Local builds refresh the affected lock files when dependencies change. Review and commit those changes so CI can restore in locked mode.

## Update to a newer release

Builder carries the shared files of its release, so the update needs no checkout of Genbox/Sdk. The shared rules of `.editorconfig`, `.gitignore`, and `.gitattributes` are those files in the root of Genbox.Sdk. Run it in the root of the repository.

Change `Genbox.Sdk.Build` in `global.json` to the new release and **commit that change first**. This selects the version of Builder that will install the shared files. The .NET CLI needs a working SDK and Build pin to start Builder. For a checkout missing `global.json`, copy the file from a starter for the desired release first.

```powershell
dotnet Build.cs -- update
dotnet Build.cs -- update --apply
dotnet restore --force-evaluate
```

The first `update` lists the files it would change and writes nothing. If the root has several solutions, restore each one by name, for example `dotnet restore MyLibrary.slnx --force-evaluate`.

Before writing any file, `update --apply` checks Git status for every path it would change. Staged and unstaged edits, deletions, untracked files and ignored files at those paths stop the update. Commit, stash or move the listed changes first. Other edits can stay in the checkout, including a `global.json` that already matches the release byte for byte. Every replaced file is committed, so Git can undo a failed update. After a successful update, the next preview should report that everything is current.

| File | Change |
| --- | --- |
| `global.json` | Replaced in full, including the .NET SDK version and roll-forward policy, Microsoft Testing Platform runner and all eight Genbox SDK pins |
| `.editorconfig`, `.gitignore`, `.gitattributes` | Replaced by the shared files of the release, and created when missing |
| `<solution>.sln.DotSettings` | Rider and ReSharper settings of each root `.slnx`, replaced or created. Keep personal settings in `<solution>.sln.DotSettings.user` |

Builder compares all files byte for byte with the release and installs exact copies. **Any extra keys, comments or formatting in a committed `global.json` are replaced.** Preview the update before applying it. The release pins `Genbox.Sdk.Build`, Library, SourceGenerator, Console, Web, Test, Benchmark and Example to the same version. Adding a project with a different role requires no pin edits. Only the SDKs you reference need to be restored.

Review the diff, especially rules for line endings and binary files. Commit it with the refreshed lock files in one pull request. Roll back by reverting that pull request.

Declare each `.slnx` as a `Solution` action. Pass the expected NuGet packages after the path, for example `new Solution("MyLibrary.slnx", Package.Library("Genbox.MyLibrary"))`. Use `new Solution("Samples.slnx")` to build a solution without packing it. Choose `Package.PrivateLibrary` for libraries that require symbols and XML documentation without Source Link validation. Declare source generators with `Package.SourceGenerator` and .NET tools with `Package.Tool`. Move permanent MSBuild properties to `Directory.Build.props` or `Src/Directory.Build.props`. Update any workflow that selected a custom test name to pass the test project filename without the extension. Include each project that `build` must compile in a configured solution. For a benchmark with a custom `Name`, specify a single project. Remove `Name` to keep a wildcard. Run `dotnet Build.cs -- list` to check the actions. See [Builder configuration](Builder.md#configuration).

`update` leaves `Build.cs`, the project files, `Src/Directory.Build.*`, `nuget.config`, and the workflows alone. Those belong to the repository.

## Local rules

Keep custom rules, including Git LFS patterns, in an `.editorconfig`, `.gitignore`, or `.gitattributes` under `Src/` or the folder that owns the files. `update` replaces only the root files.

Each role SDK loads the shared analyzer settings at `global_level = 50` and its own at level `60`. A repository can keep its own `.globalconfig` at level `100`. The shared `.editorconfig` holds formatting and code style for every role. Severities in an `.editorconfig` win over the SDK's analyzer settings, so move role-specific severities from an existing `.editorconfig` into a `.globalconfig`.

## CI environments

Shared validation runs on `ubuntu-latest` and reads no repository variables. A repository that needs other systems sets `runners` in its own `ci.yml`, for example `runners: '["ubuntu-latest","windows-latest"]'`. The [shared workflows](https://github.com/Genbox/.github/blob/main/.github/workflows/README.md#build-and-test) document every input.

`update` leaves an existing repository's workflows alone. To move them to the current shared release:

- Pin shared workflows and actions to the full commit SHA of the release, with the version as a comment.
- Remove the caller matrix, its concurrency block for validation, and every input other than `runners`, `pack` and `coverage`. Keep concurrency groups for publishing and other jobs.
- Set `pack: false` in a repository that declares no packages and `coverage: false` in one without tests. Packing on a version tag enables the release checks.
- Delete `codeql.yml` and the repository variables `CI_RUNNERS`, `CI_DOTNET_VERSIONS`, `CI_LFS`, `CI_BINLOG` and `ENABLE_CODEQL`.
- Reduce the NuGet publish job to the `publish-nuget` action step on `ubuntu-latest`. Keep it in its original workflow with `environment: nuget` and `id-token: write`.
- Replace the shared `setup-dotnet` action in custom jobs with `actions/setup-dotnet` and `global-json-file: global.json`.

Upgrade Builder and the shared validation workflow together. Custom jobs should pass `--coverage` to `test` or `pack` and remove the separate report command.

Before releasing the SDK, run `./Scripts/Test-Templates.ps1 -ValidateWorkflowPins` in the SDK checkout. The check reads the published workflow and action files at the exact SHAs in the SDK and generated starters. Ordinary template tests validate the generated structure without fetching those files.

## Git LFS

The shared `.gitattributes` stores binary files directly in Git. If the repository uses LFS, run `git lfs ls-files --name-only` before replacing the root rules and save the list for comparison. Move each custom filter into the directory that holds the matching files. For example, a rule in `Src/.gitattributes` cannot cover files in `Docs/`, `Papers/` or `TestData/`.

Patterns are relative to the file that defines them. A root rule for `Docs/*.psd` becomes the following in `Docs/.gitattributes`.

```text
*.psd filter=lfs diff=lfs merge=lfs -text
```

Before renormalizing, check a file in each affected directory with `git check-attr filter -- Docs/example.psd`. Expect `filter: lfs`. After renormalizing, run `git lfs ls-files --name-only` again and compare it with the saved list. Resolve unexpected changes before committing.

Shared validation downloads the files. In custom jobs, set `lfs: true` on checkout steps that need the files.

## Existing repositories

Before changing the build, save the current test results and Release packages for the [migration checklist](#migration-checklist).

1. Copy `nuget.config` from a generated starter, so every package comes from nuget.org. Copy the starter’s entire `global.json` to select the SDKs and Microsoft Testing Platform. Migrate tests to xUnit v3, remove VSTest dependencies and let the Test role supply the runner. Change each project's `Sdk` attribute to its role and remove the copied imports the SDK replaces. Keep explicit project references and package metadata. Console, Web, Test, Example and Benchmark can omit a single `net10.0` target. Keep other framework declarations.
2. Rename project files and folders to the short name, or keep `Genbox.` names: the SDK does not add the prefix twice. Remove `AssemblyName`, `RootNamespace`, and `PackageId` settings that only added the prefix.
3. Copy `Build.cs` from the same starter, add one `Solution` action per `.slnx` file and add test, benchmark and module actions as needed. Pass the expected packages after the path of each solution that produces NuGet packages.
4. Copy custom rules from the root `.editorconfig`, `.gitignore`, and `.gitattributes` into the corresponding files in each affected directory. Follow the [Git LFS checks](#git-lfs) for any LFS files. Leave the originals clean in Git. Run `dotnet Build.cs -- update` to preview, then `dotnet Build.cs -- update --apply` to replace the root files. Review the rules before running `git add --renormalize .` and inspect the staged changes with `git diff --cached --stat`.
5. Keep repository package versions on the `PackageReference` items, or in a root `Directory.Packages.props` that turns on central package management. Remove redundant entries for packages the SDK manages and settings that duplicate SDK defaults.
6. For shared CI, call the workflows and actions in Genbox/.github from the repository's own workflows, as a generated starter does. See [the shared workflows](https://github.com/Genbox/.github/blob/main/.github/workflows/README.md). Keep the repository's triggers, permissions, and the file name of its trusted publishing workflow.
7. Restore, and commit the lock files.
8. For a library that is at version 1 or later, [create the public API baselines](Project-Configuration.md#public-api-and-package-compatibility), then review them.

Retire the copied Template imports after moving any custom rules. The .NET SDK continues to import `Src/Directory.Build.*` automatically. Merge the role and analyzer props into `Src/Directory.Build.props`, conditioning the relevant groups on `SdkRole`.

### Migration checklist

Before merging, compare the migrated repository with the previous build. Skip checks for project types the repository does not contain.

- [ ] The solution builds in Debug and Release. Run `dotnet Build.cs -- build --configuration Debug` and `dotnet Build.cs -- build --configuration Release`.
- [ ] All existing tests run and pass under xUnit v3 with Microsoft Testing Platform. Run `dotnet Build.cs -- test` in both configurations and run any [opt-in test groups](Builder.md#opt-in-test-groups) separately. Compare discovered and skipped tests with the saved results.
- [ ] Assembly names, root namespaces and target frameworks match the intended values. Review any naming changes, especially the `Genbox.` prefix in Debug.
- [ ] `dotnet Build.cs -- pack --configuration Release` produces the expected NuGet packages. Compare package IDs, contents, dependencies, metadata, symbols and public API baselines with the previous build or last published release.
- [ ] Benchmark and example projects compile, including any projects outside the solution.
- [ ] Repository-specific build settings, analyzer rules and workflow triggers still apply. For [Git LFS](#git-lfs), the tracked paths match the pre-migration list, including files outside `Src/`.
- [ ] CI restores locked dependencies from a clean checkout and passes without local package paths or local SDK versions.
- [ ] `dotnet Build.cs -- update` reports `Everything is current.`

## Package feed

The project SDKs, Builder, and the templates are public packages on NuGet.org. The release workflow publishes them with trusted publishing. Restoring them needs no sign-in, no token, and no repository secret.

### In a repository

The `nuget.config` of a starter has only the nuget.org source. Its package source mapping takes every package, including `Genbox.Sdk.*`, from nuget.org.

### What a public repository shows

The repository's workflows, `Build.cs`, and `.editorconfig` are public. The shared workflows upload no binary build logs. Signed-in GitHub users can [download the other artifacts](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/download-workflow-artifacts), including test reports, coverage and packages built by the repository.

Moving to the shared workflows does not delete old caches or artifacts. Remove any existing NuGet caches and binary log artifacts before making a repository public.

### A build that is not released

`Scripts/Pack-Local.ps1` packs all ten packages into `artifacts/packages` by default. Each invocation appends a timestamp and random suffix to the SDK version, such as `0.1.0-local.20261220021000000.g1a2b3c4d`. Existing builds and NuGet cache entries stay available. Use `-Packages` to choose another output directory.

```powershell
./Scripts/Pack-Local.ps1 -Repository ../MyLibrary
```

The script reads `msbuild-sdks` as JSON and updates only the Genbox SDK entries in a prerelease copy under `artifacts/pins/`. The packages embed that copy.

With `-Repository`, the script edits the `nuget.config` and `global.json` of that repository. If the repository defines package sources in `nuget.config`, the script points the `genbox` source at the local feed and adds the source and the `Genbox.Sdk.*` mapping when needed. Otherwise the repository keeps its inherited NuGet settings. Those sources must already resolve `Genbox.Sdk.*` from the local feed. Save local edits first and keep these development changes out of commits.

The script leaves restore to the next build. When a repository has several solutions, select one in Builder, for example `dotnet Build.cs -- build --name MyLibrary`.

A new repository takes its SDK pins from the installed template package, so install the packed templates first. Then pass the directory as the feed:

```powershell
./Scripts/Pack-Local.ps1
dotnet new install (Get-ChildItem ./artifacts/packages/Genbox.Sdk.Templates.*-local.*.nupkg | Sort-Object LastWriteTime | Select-Object -Last 1).FullName
dotnet new genbox-library -n MyLibrary --sdk-source (Resolve-Path ./artifacts/packages).Path
```

The generated `nuget.config` names the `--sdk-source` feed `genbox` and maps the SDK packages to it. Before committing, remove that source and its mapping, and set the SDK versions in `global.json` to a published release. Run `dotnet new install Genbox.Sdk.Templates` to return to the released templates.

To pack a local feed without the tests, run `dotnet pack Genbox.Sdk.slnx -c Release -o artifacts/packages`. Install the template package from that folder with `dotnet new install ./artifacts/packages/<package file>`.

## GitHub defaults

[Genbox/.github](https://github.com/Genbox/.github) provides sponsorship links, contribution and security policies, and issue and PR templates. GitHub uses these when a repository has no file of its own. Existing repositories can remove copied `FUNDING.yml` and issue templates to inherit the defaults. Keep deliberate local overrides, the repository's `LICENSE` and `CODEOWNERS`, and its triggers and release authentication. [GitHub community health files](https://docs.github.com/en/communities/setting-up-your-project-for-healthy-contributions/creating-a-default-community-health-file)

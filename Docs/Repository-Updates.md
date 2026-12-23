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

Declare each `.slnx` as a `Solution` action. Pass the expected NuGet packages after the path, for example `new Solution("MyLibrary.slnx", Package.Library("Genbox.MyLibrary"))`. Use `new Solution("Samples.slnx")` to build a solution without packing it. Choose `Package.PrivateLibrary` for libraries that require symbols and XML documentation without Source Link validation. Declare source generators with `Package.SourceGenerator` and .NET tools with `Package.Tool`. Include each project that `build` must compile in a configured solution. Run `dotnet Build.cs -- list` to check the actions. See [Builder configuration](Builder.md#configuration).

`update` leaves `Build.cs`, the project files, `Src/Directory.Build.*`, any `nuget.config`, and the workflows alone. Those belong to the repository.

## Local rules

Keep custom rules, including Git LFS patterns, in an `.editorconfig`, `.gitignore`, or `.gitattributes` under `Src/` or the folder that owns the files. `update` replaces only the root files.

Each role SDK loads the shared analyzer settings at `global_level = 50` and its own at level `60`. A repository can keep its own `.globalconfig` at level `100`. The shared `.editorconfig` holds formatting and code style for every role. Severities in an `.editorconfig` win over the SDK's analyzer settings, so keep role-specific severities in a `.globalconfig`.

## CI environments

Shared validation runs on `ubuntu-latest` and reads no repository variables. A repository that needs other systems sets `runners` in its own `ci.yml`, for example `runners: '["ubuntu-latest","windows-latest"]'`. The [shared workflows](https://github.com/Genbox/.github/blob/main/.github/workflows/README.md#build-and-test) document every input.

`update` leaves an existing repository's workflows alone. Upgrade Builder and the shared validation workflow together.

Before releasing the SDK, run `./Scripts/Test-Templates.ps1 -ValidateWorkflowPins` in the SDK checkout. The check reads the published workflow and action files at the exact SHAs in the SDK and generated starters. Ordinary template tests validate the generated structure without fetching those files.

## Git LFS

The shared `.gitattributes` stores binary files directly in Git. If the repository uses LFS, run `git lfs ls-files --name-only` before replacing the root rules and save the list for comparison. Move each custom filter into the directory that holds the matching files. For example, a rule in `Src/.gitattributes` cannot cover files in `Docs/`, `Papers/` or `TestData/`.

Patterns are relative to the file that defines them. A root rule for `Docs/*.psd` becomes the following in `Docs/.gitattributes`.

```text
*.psd filter=lfs diff=lfs merge=lfs -text
```

Before renormalizing, check a file in each affected directory with `git check-attr filter -- Docs/example.psd`. Expect `filter: lfs`. After renormalizing, run `git lfs ls-files --name-only` again and compare it with the saved list. Resolve unexpected changes before committing.

Shared validation downloads the files. In custom jobs, set `lfs: true` on checkout steps that need the files.

## Package feed

The project SDKs, Builder, and the templates are public packages on NuGet.org. The release workflow publishes them with trusted publishing. Restoring them needs no sign-in, no token, and no repository secret.

### In a repository

A starter has no `nuget.config`. NuGet uses the sources of the machine, which are nuget.org alone by default and on the runners of GitHub. Add a `nuget.config` only when the repository needs another source.

### What a public repository shows

The repository's workflows, `Build.cs`, and `.editorconfig` are public. The shared workflows upload no binary build logs. Signed-in GitHub users can [download the other artifacts](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/download-workflow-artifacts), including test reports, coverage and packages built by the repository.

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

Only `--sdk-source` generates a `nuget.config`. It names that feed `genbox` and maps the SDK packages to it. Before committing, delete the file, remove it from the solution, and set the SDK versions in `global.json` to a published release. Run `dotnet new install Genbox.Sdk.Templates` to return to the released templates.

To pack a local feed without the tests, run `dotnet pack Genbox.Sdk.slnx -c Release -o artifacts/packages`. Install the template package from that folder with `dotnet new install ./artifacts/packages/<package file>`.

## GitHub defaults

[Genbox/.github](https://github.com/Genbox/.github) provides sponsorship links, contribution and security policies, and issue and PR templates. GitHub uses these when a repository has no file of its own. A repository keeps its deliberate local overrides, its `LICENSE` and `CODEOWNERS`, and its triggers and release authentication. [GitHub community health files](https://docs.github.com/en/communities/setting-up-your-project-for-healthy-contributions/creating-a-default-community-health-file)

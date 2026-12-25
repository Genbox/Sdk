function New-Library {
    # The full library starter with the metadata and the remote that a pack needs.
    $library = New-Repository genbox-library Greeter -Workflows Publish
    Invoke-Tool git @('-C', $library, 'remote', 'add', 'origin', 'https://github.com/Genbox/Greeter.git') | Out-Null
    Set-PackageMetadata $library Greeter
    Save-Commit $library 'Set the package metadata'
    return $library
}

function Test-LibraryPipeline {
    # A library with every feature: the starter files, test groups, local and CI builds, packing and benchmarks.
    $library = New-Library
    Assert-That ((Get-Content -LiteralPath (Join-Path $library 'README.md') -Raw) -match 'github\.com/Genbox/Greeter') 'The README links to the Genbox GitHub account.'
    Assert-That (!(Test-Path -LiteralPath (Join-Path $library 'Src/Directory.Build.props')) -and !(Test-Path -LiteralPath (Join-Path $library 'Src/Directory.Packages.props'))) 'The SDK holds the package identity and the package versions.'
    Assert-That ((Get-Content -LiteralPath (Join-Path $library 'LICENSE.txt') -Raw) -match 'Ian Qvist') 'The license names the author.'
    Assert-That ((Get-Content -LiteralPath (Join-Path $library 'LICENSE.txt') -Raw) -match "Copyright \(c\) $((Get-Date).Year) ") 'The license has the year of creation.'
    Assert-That ((Invoke-Builder $library @('update')) -match 'Everything is current\.') 'A new library repository needs no update.'

    # A second xUnit project stands in for a provider suite. It has no external services or credentials.
    $live = New-Item -ItemType Directory -Path (Join-Path $library 'Src/Greeter.LiveTests')
    $liveProject = Join-Path $live.FullName 'Greeter.LiveTests.csproj'
    Copy-Item -LiteralPath (Join-Path $library 'Src/Greeter.Tests/Greeter.Tests.csproj') -Destination $liveProject
    Copy-Item -LiteralPath (Join-Path $library 'Src/Greeter.Tests/GreetingTests.cs') -Destination $live.FullName
    Add-BuildAction $library 'new Test("Greeter.LiveTests") { Group = "live" }'
    $actions = Invoke-Builder $library @('list')
    Assert-That ($actions -match '(?m)^pack +Greeter ' -and $actions -match 'Greeter.LiveTests.+--group live') 'list shows solution packing and opt-in groups.'
    $group = Invoke-Builder $library @('list', '--group', 'live')
    Assert-That ($group -match '^test +Greeter\.LiveTests ' -and $group -notmatch 'Greeter\.Tests|## Build:') 'list --group reports only that group.'
    $invalid = Invoke-Builder $library @('test', '--invalid') -ExpectFailure
    Assert-That ($invalid -match 'Unknown option' -and [regex]::Matches($invalid, '## Build: builder').Count -eq 1) 'Parse errors have one Builder summary.'
    $unknown = Invoke-Builder $library @('list', '--group', 'missing') -ExpectFailure
    Assert-That ($unknown -match 'Unknown test group' -and $unknown -notmatch '## Build:') 'A failed list only prints the error.'
    $failed = Invoke-Builder $library @('test', '--name', 'Missing.Tests') -ExpectFailure
    Assert-That ($failed -match 'No test action named' -and [regex]::Matches($failed, '## Build: test').Count -eq 1) 'Execution failures produce one summary even before a stage starts.'
    Invoke-DotNet $library @('restore', $liveProject) | Out-Null
    Save-Commit $library 'Add the opt-in provider tests'
    # Exercise the local path on CI too.
    $validation = Invoke-Builder $library @('test', '--configuration', 'Debug') -Local
    $localBuild = Invoke-Builder $library @('build', '--configuration', 'Debug', '--binlog', '--output', 'artifacts/diagnostic') -Local
    Assert-TestResult $validation 'Greeter.Tests' 1
    Assert-That ($localBuild -match 'dotnet build .*Greeter\.slnx' -and $localBuild -notmatch 'dotnet build .*\.csproj') 'The build command compiles only the solution.'
    Assert-That (($validation + $localBuild) -notmatch 'dotnet restore |dotnet build .*--no-restore') 'Each build restores in the same dotnet invocation.'
    Assert-That (($validation + $localBuild) -notmatch '--no-incremental') 'Local builds and tests allow incremental compilation.'
    Assert-That (!(Test-Path -LiteralPath (Join-Path $library 'artifacts/build/debug/logs'))) 'Local tests skip binary logs by default.'
    Assert-That (@(Get-ChildItem -LiteralPath (Join-Path $library 'artifacts/diagnostic/logs') -Filter '*.binlog').Count -gt 0) '--binlog saves the build log.'
    Assert-That (($validation + $localBuild) -notmatch 'dotnet pack ') 'Local builds and tests skip NuGet packaging.'
    foreach ($output in 'artifacts/build/debug', 'artifacts/diagnostic') {
        Assert-That (!(Test-Path -LiteralPath (Join-Path $library "$output/packages"))) 'Local builds and tests create no package output.'
    }
    Assert-That ($validation -match 'dotnet test --project .*Greeter\.Tests\.csproj' -and $validation -notmatch 'dotnet build .*Greeter\.Tests\.csproj|--no-build') 'Local dotnet test builds and runs the standalone project in one invocation.'
    $pack = Invoke-Builder $library @('pack', '--coverage', '--configuration', 'Release', '--continuous-integration', '--output', 'artifacts/ci')
    Assert-That (!(Test-Path -LiteralPath (Join-Path $library 'artifacts/ci/logs'))) 'CI packs skip binary logs without --binlog.'
    Assert-That (($validation + $pack) -notmatch 'Greeter\.LiveTests\.csproj') 'Default tests and packaging exclude the provider suite.'
    $group = Invoke-Builder $library @('test', '--coverage', '--group', 'LIVE', '--continuous-integration', '--output', 'artifacts/ci')
    Assert-TestResult $group 'Greeter.LiveTests' 1
    Assert-That ($group -notmatch 'Greeter\.Tests\.csproj') 'Explicit group selection excludes the default tests.'
    Assert-That (Test-Path -LiteralPath (Join-Path $library 'artifacts/ci/groups/live/coverage/index.html')) 'The group has a separate coverage report.'
    Assert-Assembly $library Greeter -Framework netstandard2.0
    Test-LibraryPackage (Join-Path $library 'artifacts/ci/packages')
    Assert-That (Test-Path -LiteralPath (Join-Path $library 'artifacts/ci/coverage/index.html')) 'The group leaves the pack coverage report intact.'
    $testFile = Join-Path $live.FullName 'GreetingTests.cs'
    $original = [IO.File]::ReadAllText($testFile)
    try {
        [IO.File]::WriteAllText($testFile, $original.Replace('Hello, Ada!', 'Coverage probe'))
        $failure = Invoke-Builder $library @('test', '--coverage', '--group', 'live', '--output', 'artifacts/failure') -ExpectFailure
        Assert-That ($failure -match 'Coverage probe' -and (Test-Path -LiteralPath (Join-Path $library 'artifacts/failure/groups/live/coverage/index.html'))) 'Failed tests retain the failure and produce coverage.'
    } finally { [IO.File]::WriteAllText($testFile, $original) }
    Test-Benchmark $library
    Test-PackageSources $library
}

function Test-LibraryPackage {
    param([string]$Feed)
    $files = @(Get-ChildItem -LiteralPath $Feed -Filter 'Genbox.Greeter.*.nupkg')
    Assert-That ($files.Count -eq 1) 'The library packs as Genbox.Greeter.'
    $package = Read-Package $files[0].FullName
    $libraries = @($package.Entries | Where-Object { $_ -like 'lib/*.dll' })
    Assert-That (($libraries -join ',') -ceq 'lib/netstandard2.0/Genbox.Greeter.dll') "The library targets only .NET Standard 2.0. Found $($libraries -join ', ')."
    $metadata = $package.Metadata
    Assert-That ($metadata.authors -eq 'Ian Qvist') 'The package author is the SDK default.'
    Assert-That ($metadata.copyright -match '^Copyright \d{4}, by Ian Qvist\. All rights reserved\.$') 'The package copyright names the author.'
    Assert-That ($metadata.projectUrl -eq 'https://github.com/Genbox/Greeter') 'The project URL comes from the Git remote without .git.'
    Assert-That ($metadata.repository.url -match '^https://github\.com/Genbox/Greeter(\.git)?$') 'The repository URL comes from the Git remote.'
}

function Test-Benchmark {
    param([string]$library)
    Assert-That ((Invoke-Builder $library @('list')) -match 'benchmark +\S+ +.*Greeter\.Benchmarks\.csproj') 'The benchmark action names the benchmark project.'
    # PowerShell on Unix expands a bare * into filenames before dotnet receives it.
    $benchmark = 'Genbox.Greeter.Benchmarks.GreetingBenchmarks.Create'
    $dry = Invoke-DotNet $library @('run', '--project', 'Src/Greeter.Benchmarks/Greeter.Benchmarks.csproj', '--configuration', 'Release', '--', '--filter', $benchmark, '--job', 'Dry')
    Assert-That ($dry -match 'executed benchmarks: 1\b' -and $dry -match 'LaunchCount=1' -and $dry -notmatch 'Benchmarks with issues') "BenchmarkDotNet honors the requested dry job. Output:`n$dry"
    Assert-That (@(Get-ChildItem -LiteralPath (Join-Path $library 'BenchmarkDotNet.Artifacts') -Recurse -Filter '*-report.csv').Count -eq 1) 'The local benchmark run keeps its CSV report.'
}

function Test-PackageSources {
    param([string]$library)
    # With --sdk-source, the SDK packages come from the genbox source alone. Without it, the starter has no nuget.config.
    $sources = Get-Content -LiteralPath (Join-Path $library 'nuget.config') -Raw
    Assert-That ($sources -match '<add key="genbox" value="[^"]+" />') 'nuget.config has the genbox source given with --sdk-source.'
    Assert-That ($sources -match '(?s)<packageSource key="genbox">.*<package pattern="Genbox\.Sdk\.\*" />') 'nuget.config maps the SDK packages to the genbox source.'
    $remote = Join-Path $context.Repositories 'Remote'
    Invoke-DotNet $context.Root @('new', 'genbox-app', '--name', 'Remote', '--output', $remote, '--no-restore', '--debug:custom-hive', $context.Hive) | Out-Null
    Assert-That (!(Test-Path -LiteralPath (Join-Path $remote 'nuget.config'))) 'A starter without --sdk-source has no nuget.config.'
    $solution = Get-Content -LiteralPath (Join-Path $remote 'Remote.slnx') -Raw
    Assert-That (!$solution.Contains('nuget.config')) 'The solution of a starter without --sdk-source does not list nuget.config.'
}

function Test-RepositoryUpdate {
    $repository = New-Library
    # The packaged host must update a real SDK version with JSON reflection disabled.
    $globalJson = Join-Path $Repository 'global.json'
    $pins = Get-Content -LiteralPath $globalJson -Raw | ConvertFrom-Json -AsHashtable
    $pins['msbuild-sdks']['Genbox.Sdk.Library'] = '0.0.0-previous'
    $pins | ConvertTo-Json | Set-Content -LiteralPath $globalJson
    $rules = Join-Path $Repository '.editorconfig'
    $ignore = Join-Path $Repository '.gitignore'
    Add-Content -LiteralPath $rules -Value '# Previous release'
    Save-Commit $Repository 'Simulate an earlier version of the Library SDK and shared rules'
    $before = Get-Content -LiteralPath $rules -Raw

    Add-Content -LiteralPath $ignore -Value '# A local edit.'
    $plan = Invoke-Builder $Repository @('update')
    Assert-That ($plan -match 'Would update global\.json') 'Preview lists the outdated Library pin.'
    Assert-That ($plan -match 'Would update \.gitignore') 'Preview lists the locally edited rules.'
    $blocked = Invoke-Builder $Repository @('update', '--apply') -ExpectFailure
    Assert-That ($blocked -match 'would overwrite local changes' -and $blocked -match '\.gitignore') 'Apply identifies the uncommitted file.'
    Assert-That ((Get-Content -LiteralPath $rules -Raw) -ceq $before) 'The conflict prevents changes to earlier files too.'
    Assert-That ((Get-Content -LiteralPath $ignore -Raw) -match 'A local edit') 'The local edit survives.'

    Save-Commit $Repository 'Keep a recoverable copy of the previous rules'
    $notes = Join-Path $Repository 'README.md'
    Add-Content -LiteralPath $notes -Value 'Unrelated work in progress.'
    Invoke-Builder $Repository @('update', '--apply') | Out-Null
    Assert-Pins $Repository
    $updated = Get-Content -LiteralPath $globalJson -Raw | ConvertFrom-Json -AsHashtable
    Assert-That ($updated['msbuild-sdks']['Genbox.Sdk.Library'] -ceq $context.Version) 'The packaged Builder updates the Library pin.'
    Assert-That ((Get-Content -LiteralPath $notes -Raw) -match 'Unrelated work in progress') 'Unrelated changes survive an update.'
    Assert-That ((Get-Content -LiteralPath $ignore -Raw) -notmatch 'A local edit') 'Update replaces the committed shared rules.'
    Assert-That ((Invoke-Builder $Repository @('update')) -match 'Everything is current\.') 'The repository is current after the update.'
}

function Test-MultiTargetLibrary {
    # Compatible frameworks can add APIs, including the interfaces newer runtimes add to enums.
    $multi = New-Repository genbox-library Multi @('--tests', 'false', '--examples', 'false', '--benchmarks', 'false', '--workflows', 'false')
    $project = Join-Path $multi 'Src/Multi/Multi.csproj'
    $xml = [xml](Get-Content -LiteralPath $project -Raw)
    $xml.Project.PropertyGroup.SelectSingleNode('TargetFramework').InnerText = 'netstandard2.0;net10.0'
    $xml.Save($project)
    $text = [IO.File]::ReadAllText($project) -replace '<(/?)TargetFramework>', '<$1TargetFrameworks>'
    $text = $text.Replace('</TargetFrameworks>', '</TargetFrameworks><IncludePolyfill>Index</IncludePolyfill>')
    [IO.File]::WriteAllText($project, $text)
    Set-PackageMetadata $multi Multi
    Copy-Item -LiteralPath (Join-Path $context.Fixtures 'Mood.cs'), (Join-Path $context.Fixtures 'NetOnly.cs'), (Join-Path $context.Fixtures 'LastItem.cs') -Destination (Join-Path $multi 'Src/Multi')
    Invoke-DotNet $multi @('restore', $project) | Out-Null
    Save-Commit $multi 'Target netstandard2.0 and net10.0 with an enum, a .NET-only API and an index from the end'
    Invoke-Builder $multi @('pack', '--configuration', 'Release', '--continuous-integration', '--output', 'artifacts/ci') | Out-Null
    $file = Get-ChildItem -LiteralPath (Join-Path $multi 'artifacts/ci/packages') -Filter 'Genbox.Multi.*.nupkg' | Select-Object -First 1
    $package = Read-Package $file.FullName
    Assert-That (($package.Entries -contains 'lib/netstandard2.0/Genbox.Multi.dll') -and ($package.Entries -contains 'lib/net10.0/Genbox.Multi.dll')) 'The package holds both frameworks.'

    Assert-That (!(Test-Path -LiteralPath (Join-Path $multi 'Src/Multi/CompatibilitySuppressions.xml'))) 'Compatible additions need no suppressions.'

    Copy-Item -LiteralPath (Join-Path $context.Fixtures 'LostInterface.cs') -Destination (Join-Path $multi 'Src/Multi')
    $pack = Invoke-DotNet $multi @('pack', $project, '--configuration', 'Release', '--output', 'artifacts/check') -ExpectFailure
    Assert-That ($pack -match "CP0008: Type 'Genbox\.Multi\.LostInterface'") "Removing an interface still fails package validation. Output:`n$pack"
    Assert-That ($pack -notmatch 'CP0001|ISpanFormattable') "Compatible additions must pass validation. Output:`n$pack"

    $strict = Invoke-DotNet $multi @('pack', $project, '--configuration', 'Release', '--output', 'artifacts/strict', '-p:EnableStrictModeForCompatibleFrameworksInPackage=true') -ExpectFailure
    Assert-That ($strict -match "CP0001: Type 'Genbox\.Multi\.NetOnly'") "Strict mode rejects framework-specific additions. Output:`n$strict"
}

function Test-MinimalLibrary {
    # A library without optional features: one project, built by Builder.
    $minimal = New-Repository genbox-library Plain @('--tests', 'false', '--examples', 'false', '--benchmarks', 'false', '--pack', 'false', '--workflows', 'false')
    Invoke-Builder $minimal @('test', '--configuration', 'Release', '--continuous-integration') | Out-Null
    Assert-Assembly $minimal Plain -Framework netstandard2.0
}
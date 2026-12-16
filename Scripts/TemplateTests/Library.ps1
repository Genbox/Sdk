function Test-RepositoryUpdate {
    param([string]$Repository)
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
    Assert-That ($updated['msbuild-sdks']['Genbox.Sdk.Library'] -ceq $version) 'The packaged Builder updates the Library pin.'
    Assert-That ((Get-Content -LiteralPath $notes -Raw) -match 'Unrelated work in progress') 'Unrelated changes survive an update.'
    Assert-That ((Get-Content -LiteralPath $ignore -Raw) -notmatch 'A local edit') 'Update replaces the committed shared rules.'
    Assert-That ((Invoke-Builder $Repository @('update')) -match 'Everything is current\.') 'The repository is current after the update.'
}

function Test-SolutionConfiguration {
    param([string]$Repository)
    $solution = Join-Path $Repository 'Greeter.slnx'
    $originalSolution = Get-Content -LiteralPath $solution -Raw
    $xml = [xml]$originalSolution
    $extras = $xml.SelectSingleNode("//Project[contains(@Path,'Greeter.Extras.csproj')]")
    $extras.InnerXml = '<Build Solution="Release|*" Project="false" />'
    $tests = $xml.SelectSingleNode("//Project[contains(@Path,'Greeter.Tests.csproj')]")
    $tests.InnerXml = '<BuildType Solution="Release|*" Project="Debug" />'
    try {
        $xml.Save($solution)
        $arguments = 'pack', '--configuration', 'Release', '--continuous-integration', '--output', 'artifacts/mapped'
        $report = Invoke-Builder $Repository $arguments -ExpectFailure
        Assert-That ($report -match 'dotnet test --project .*Greeter\.Tests\.csproj.*--configuration Release' -and $report -notmatch 'dotnet build .*Greeter\.Tests\.csproj') 'Tests mapped to Debug in the solution build and run in Release through dotnet test.'
        Assert-That ($report -match 'Missing expected packages: Genbox\.Greeter\.Extras') 'An excluded package is reported as missing.'
    }
    finally {
        Set-Content -LiteralPath $solution -NoNewline -Value $originalSolution
    }
}

function Test-Library {
    # A library with every feature: the full pipeline.
    $library = New-Repository genbox-library Greeter -Workflows Publish
    Assert-That ((Get-Content -LiteralPath (Join-Path $library 'README.md') -Raw) -match 'github\.com/Genbox/Greeter') 'The README links to the Genbox GitHub account.'
    Assert-That (!(Test-Path -LiteralPath (Join-Path $library 'Src/Directory.Build.props')) -and !(Test-Path -LiteralPath (Join-Path $library 'Src/Directory.Packages.props'))) 'The SDK holds the package identity and the package versions.'
    Assert-That ((Get-Content -LiteralPath (Join-Path $library 'LICENSE.txt') -Raw) -match 'Ian Qvist') 'The license names the author.'
    Assert-That ((Get-Content -LiteralPath (Join-Path $library 'LICENSE.txt') -Raw) -match "Copyright \(c\) $((Get-Date).Year) ") 'The license has the year of creation.'
    Assert-That ((Invoke-Builder $library @('update')) -match 'Everything is current\.') 'A new library repository needs no update.'
    Invoke-Tool git @('-C', $library, 'remote', 'add', 'origin', 'https://github.com/Genbox/Greeter.git') | Out-Null
    Set-PackageMetadata $library Greeter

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
    Save-Commit $library 'Add the opt-in provider tests and package metadata'
    # Exercise the local path on CI too.
    $ci = $env:GITHUB_ACTIONS, $env:CI
    try {
        $env:GITHUB_ACTIONS = $env:CI = $null
        $validation = Invoke-Builder $library @('test', '--configuration', 'Debug')
        $localBuild = Invoke-Builder $library @('build', '--configuration', 'Debug', '--binlog', '--output', 'artifacts/diagnostic')
    }
    finally { $env:GITHUB_ACTIONS, $env:CI = $ci }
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
    }
    finally { [IO.File]::WriteAllText($testFile, $original) }
    Test-Benchmark $library
    Test-BenchmarkAnalyzers $library
    Test-TestAnalyzers $library
    Test-ReleaseChecks $library
    Test-RepositoryUpdate $library
    Test-Verify $library

    $project = Join-Path $library 'Src/Greeter/Greeter.csproj'
    Test-ConfigureAwait $library $project
    Test-SolutionPackaging $library
    Test-PackageSources $library
    Test-PublicApi $library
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

function Test-TestAnalyzers {
    param([string]$Library)
    $file = Join-Path $Library 'Src/Greeter.Tests/TheoryCases.cs'
    try {
        # A public theory needs a public parameter type, which CA1515 would reject. An internal theory reads
        # internal MemberData, which xUnit1016 would reject.
        Copy-Item -LiteralPath (Join-Path $fixtures 'TheoryCases.cs') -Destination $file
        # xUnit reports an internal MemberData property as a run-time failure, so run the internal theory too.
        $run = Invoke-DotNet $Library @('test', '--project', 'Src/Greeter.Tests/Greeter.Tests.csproj', '--no-restore', '--configuration', 'Release', '--property:ContinuousIntegrationBuild=true', '--filter-method', '*Create_WithInternalCase_IncludesName')
        Assert-That ($run -match 'succeeded: 1\b' -and $run -match 'failed: 0\b') "The internal theory reads its internal MemberData method. Output:`n$run"
    }
    finally {
        Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
    }
}

function Test-BenchmarkAnalyzers {
    param([string]$Library)
    $project = 'Src/Greeter.Benchmarks/Greeter.Benchmarks.csproj'
    $file = Join-Path $Library 'Src/Greeter.Benchmarks/ComparisonBenchmarks.cs'
    $build = @('build', $Project, '--no-restore', '--configuration', 'Release', '-p:ContinuousIntegrationBuild=true')
    try {
        # Deliberately measure alternatives that optimization rules would normally rewrite.
        Copy-Item -LiteralPath (Join-Path $fixtures 'ComparisonBenchmarks.cs') -Destination $file
        Invoke-DotNet $Library $build | Out-Null

        # A benchmark with a parameter still needs an argument source.
        Add-Content -LiteralPath $file -Value 'public class InvalidBenchmarks { [Benchmark] public int MissingArguments(int value) => value; }'
        $invalid = Invoke-DotNet $Library $build -ExpectFailure
        Assert-That ($invalid -match 'error BDN1400') "BenchmarkDotNet rejects missing arguments. Output:`n$invalid"
    }
    finally {
        Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
    }
}

function Test-ReleaseChecks {
    param([string]$library)
    # Builder skips the check in a CI environment, where the checkout of a tag has no remote branches.
    $ci = $env:GITHUB_ACTIONS, $env:CI
    try {
        $env:GITHUB_ACTIONS = $env:CI = $null
        $release = Invoke-Builder $library @('pack', '--configuration', 'Release', '--validate-release') -ExpectFailure
    }
    finally { $env:GITHUB_ACTIONS, $env:CI = $ci }
    Assert-That ($release -match 'Push the commit first\.') 'A release of a commit that is on no remote branch fails before the build.'
    $release = Invoke-Builder $library @('pack', '--configuration', 'Release', '--validate-release', '--continuous-integration', '--property', 'PackageDescription=TODO', '--output', 'artifacts/release') -ExpectFailure
    Assert-That ($release -match 'replace the placeholder package description\.') "Builder rejects the placeholder description in the package manifest. Output:`n$release"
}

function Test-Verify {
    param([string]$library)
    # Enabling Verify changes the dependency graph. CI must reject the old lock before the explicit refresh.
    $arguments = 'test', '--configuration', 'Debug', '--property', 'IncludeVerify=true'
    $locked = Invoke-Builder $library ($arguments + '--continuous-integration') -ExpectFailure
    Assert-That ($locked -match 'NU1004') "CI rejects a stale lock file. Output:`n$locked"
    Invoke-DotNet $library @('restore', 'Greeter.slnx', '--force-evaluate', '--property:IncludeVerify=true') | Out-Null
    $withVerify = Invoke-Builder $library $arguments
    Assert-TestResult $withVerify 'Greeter.Tests' 2

    # Verify checks the managed .editorconfig and .gitattributes only once snapshots exist.
    $snapshots = foreach ($extension in 'txt', 'json', 'xml', 'bin') {
        Join-Path $library "Src/Greeter.Tests/Snapshot.verified.$extension"
    }
    try {
        foreach ($snapshot in $snapshots) { Set-Content -LiteralPath $snapshot -NoNewline -Value 'x' }
        $withSnapshots = Invoke-Builder $library $arguments
        Assert-TestResult $withSnapshots 'Greeter.Tests' 2
    }
    finally {
        Remove-Item -LiteralPath $snapshots -Force -ErrorAction SilentlyContinue
    }
}

function Test-ConfigureAwait {
    param([string]$Library, [string]$Project)
    $awaiting = Join-Path (Split-Path -Parent $Project) 'AwaitCheck.cs'
    $source = Get-Content -LiteralPath (Join-Path $fixtures 'AwaitCheck.cs') -Raw
    $build = 'build', $Project, '--configuration', 'Debug'
    try {
        Set-Content -LiteralPath $awaiting -NoNewline -Value $source
        $missing = Invoke-DotNet $Library $build -ExpectFailure
        Assert-That ($missing -match 'error CA2007') "Awaiting without ConfigureAwait fails the Library build with CA2007. Output:`n$missing"
        Set-Content -LiteralPath $awaiting -NoNewline -Value $source.Replace('await task;', 'await task.ConfigureAwait(false);')
        Invoke-DotNet $Library $build | Out-Null
    }
    finally {
        Remove-Item -LiteralPath $awaiting -Force -ErrorAction SilentlyContinue
    }
}

function Test-SolutionPackaging {
    param([string]$library)
    # A second package: a wildcard selects the test projects, and one pack of the solution packs both libraries.
    $extras = Join-Path $library 'Src/Greeter.Extras'
    New-Item -ItemType Directory -Path $extras | Out-Null
    Copy-Item -LiteralPath (Join-Path $fixtures 'Greeter.Extras.csproj'), (Join-Path $fixtures 'Shout.cs') -Destination $extras
    Invoke-DotNet $library @('sln', 'Greeter.slnx', 'add', (Join-Path $extras 'Greeter.Extras.csproj')) | Out-Null
    Edit-BuildScript $library 'Package\.Library\("Genbox\.Greeter"\)' 'Package.Library("Genbox.Greeter"), Package.Library("Genbox.Greeter.Extras")'
    Edit-BuildScript $library 'new Test\("Greeter\.Tests"\)' 'new Test("*.Tests")'
    Assert-That ((Get-Content -LiteralPath (Join-Path $library 'Build.cs') -Raw).Contains('new Solution("Greeter.slnx", Package.Library("Genbox.Greeter"), Package.Library("Genbox.Greeter.Extras"))')) 'The starter packs both libraries from one solution.'
    Invoke-DotNet $library @('restore', 'Greeter.slnx', '--force-evaluate') | Out-Null
    Test-SolutionConfiguration $library
    $multi = Invoke-Builder $library @('pack', '--configuration', 'Release', '--continuous-integration', '--output', 'artifacts/multi')
    Assert-TestResult $multi 'Greeter.Tests' 1
    $packagesPath = Join-Path $library 'artifacts/multi/packages'
    $files = @(Get-ChildItem -LiteralPath $packagesPath -Filter '*.nupkg')
    Assert-That ($files.Count -eq 2) "Expected two packages. Found $($files.Name -join ', ')."
    $packagesById = @{}
    foreach ($file in $files) {
        $metadata = (Read-Package $file.FullName).Metadata
        $packagesById[$metadata.id] = $metadata
        Assert-That ($file.Name -ceq "$($metadata.id).$($metadata.version).nupkg") "$file matches its manifest."
    }
    $packed = $packagesById['Genbox.Greeter'].version
    $extrasMetadata = $packagesById['Genbox.Greeter.Extras']
    Assert-That ($extrasMetadata.version -eq $packed) "Both packages have version $packed."
    $dependencies = $extrasMetadata.SelectNodes(".//*[local-name()='dependency' and @id='Genbox.Greeter']")
    Assert-That ($dependencies.Count -gt 0 -and !($dependencies | Where-Object version -ne $packed)) "Extras depends on Genbox.Greeter $packed."
    # Commit and push first so release validation reaches the packages produced by the solution.
    Save-Commit $library 'Add Greeter.Extras'
    Invoke-Tool git @('-C', $library, 'update-ref', 'refs/remotes/origin/main', 'HEAD') | Out-Null
    $metadata = Invoke-Builder $library @('pack', '--configuration', 'Release', '--validate-release', '--output', 'artifacts/multi-release') -ExpectFailure
    Assert-That ($metadata -match 'Genbox\.Greeter\.Extras\..*\.nupkg: replace the placeholder package description\.') "Builder rejects the default description in the Extras package. Output:`n$metadata"
}

function Test-PackageSources {
    param([string]$library)
    # With --sdk-source, the SDK packages come from the genbox source alone. Without it, every package comes from nuget.org.
    $sources = Get-Content -LiteralPath (Join-Path $library 'nuget.config') -Raw
    Assert-That ($sources -match '<add key="genbox" value="[^"]+" />') 'nuget.config has the genbox source given with --sdk-source.'
    Assert-That ($sources -match '(?s)<packageSource key="genbox">.*<package pattern="Genbox\.Sdk\.\*" />') 'nuget.config maps the SDK packages to the genbox source.'
    $remote = Join-Path $repositories 'Remote'
    Invoke-DotNet $root @('new', 'genbox-app', '--name', 'Remote', '--output', $remote, '--no-restore', '--debug:custom-hive', $hive) | Out-Null
    $default = [xml](Get-Content -LiteralPath (Join-Path $remote 'nuget.config') -Raw)
    $keys = @($default.SelectNodes('/configuration/packageSources/add') | ForEach-Object { $_.GetAttribute('key') })
    Assert-That (($keys -join ',') -ceq 'nuget.org') "The default nuget.config has only the nuget.org source. Found $($keys -join ', ')."
    $mapped = @($default.SelectNodes('/configuration/packageSourceMapping/packageSource') | ForEach-Object { "$($_.GetAttribute('key'))=$($_.package.pattern -join ';')" })
    Assert-That (($mapped -join ',') -ceq 'nuget.org=*') "The default nuget.config maps every package to nuget.org. Found $($mapped -join ', ')."
}

function Test-PublicApi {
    param([string]$library)
    # From version 1, a packaged library needs its public API baselines. The tag makes MinVer say 1.0.0, so this stays last.
    Invoke-Tool git @('-C', $library, 'tag', '--no-sign', '1.0.0') | Out-Null
    $solution = Join-Path $library 'Greeter.slnx'
    $build = 'build', $solution, '--configuration', 'Release'
    $untracked = Invoke-DotNet $library $build -ExpectFailure
    Assert-That ($untracked -match 'Version 1\.0\.0 requires public API tracking') "Version 1 without the baseline files fails the build. Output:`n$untracked"

    $script = Join-Path $root 'Scripts/Update-PublicApi.ps1'
    & $script -Repository $library -Name Greeter, Greeter.Extras
    $greeter = Get-Content -LiteralPath (Join-Path $library 'Src/Greeter/PublicAPI.Unshipped.txt')
    $extras = Join-Path $library 'Src/Greeter.Extras/PublicAPI.Unshipped.txt'
    $recorded = Get-Content -LiteralPath $extras
    Assert-That ($greeter -ccontains 'Genbox.Greeter.Greeting') "The baseline records the public API. Baseline:`n$($greeter -join "`n")"
    Assert-That ($recorded -ccontains 'Genbox.Greeter.Extras.Shout') "The baseline records the API of every project. Baseline:`n$($recorded -join "`n")"
    Invoke-DotNet $library $build | Out-Null

    Add-Content -LiteralPath $extras -Value "`nGenbox.Greeter.Extras.Removed"
    $stale = Invoke-DotNet $library $build -ExpectFailure
    Assert-That ($stale -match 'RS0017') 'Builds reject stale entries.'
    & $script -Repository $library
    Assert-That (!(Compare-Object $recorded (Get-Content -LiteralPath $extras))) 'Recording again drops the stale entry.'
    Invoke-DotNet $library $build | Out-Null
}

function Test-MultiTargetLibrary {
    # Compatible frameworks can add APIs, including the interfaces newer runtimes add to enums.
    $multi = New-Repository genbox-library Multi @('--tests', 'false', '--examples', 'false', '--benchmarks', 'false', '--workflows', 'false')
    $project = Join-Path $multi 'Src/Multi/Multi.csproj'
    $xml = [xml](Get-Content -LiteralPath $project -Raw)
    $xml.Project.PropertyGroup.SelectSingleNode('TargetFramework').InnerText = 'netstandard2.0;net10.0'
    $xml.Save($project)
    $text = [IO.File]::ReadAllText($project) -replace '<(/?)TargetFramework>', '<$1TargetFrameworks>'
    [IO.File]::WriteAllText($project, $text)
    Set-PackageMetadata $multi Multi
    Copy-Item -LiteralPath (Join-Path $fixtures 'Mood.cs'), (Join-Path $fixtures 'NetOnly.cs') -Destination (Join-Path $multi 'Src/Multi')
    Invoke-DotNet $multi @('restore', $project) | Out-Null
    Save-Commit $multi 'Target netstandard2.0 and net10.0 with an enum and a .NET-only API'
    Invoke-Builder $multi @('pack', '--configuration', 'Release', '--continuous-integration', '--output', 'artifacts/ci') | Out-Null
    $file = Get-ChildItem -LiteralPath (Join-Path $multi 'artifacts/ci/packages') -Filter 'Genbox.Multi.*.nupkg' | Select-Object -First 1
    $package = Read-Package $file.FullName
    Assert-That (($package.Entries -contains 'lib/netstandard2.0/Genbox.Multi.dll') -and ($package.Entries -contains 'lib/net10.0/Genbox.Multi.dll')) 'The package holds both frameworks.'

    Assert-That (!(Test-Path -LiteralPath (Join-Path $multi 'Src/Multi/CompatibilitySuppressions.xml'))) 'Compatible additions need no suppressions.'

    Copy-Item -LiteralPath (Join-Path $fixtures 'LostInterface.cs') -Destination (Join-Path $multi 'Src/Multi')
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

function Test-BannedSymbols {
    param([string]$Console)
    # Check each call by line so one banned overload cannot mask a missing rule for another.
    $project = 'Src/Genbox.Hello/Genbox.Hello.csproj'
    $file = Join-Path $Console 'Src/Genbox.Hello/BannedCheck.cs'
    $source = Get-Content -LiteralPath (Join-Path $fixtures 'BannedCheck.cs') -Raw
    try {
        Set-Content -LiteralPath $file -Value $source -NoNewline
        $build = @('build', $Project, '--no-restore', '--configuration', 'Release')
        $output = Invoke-DotNet $Console $build -ExpectFailure
        $lines = $source -split '\r?\n'
        for ($i = 0; $i -lt $lines.Count; $i++) {
            if ($lines[$i].EndsWith('// RS0030')) {
                $reported = $output -match "BannedCheck\.cs\($($i + 1),\d+\): error RS0030"
                Assert-That $reported "Expected RS0030 for $($lines[$i].Trim()). Output:`n$output"
            }
        }

        # The recommended alternatives must compile on their own.
        Set-Content -LiteralPath $file -NoNewline -Value (($lines -notmatch '// RS0030$') -join "`n")
        Invoke-DotNet $Console $build | Out-Null
    }
    finally {
        Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
    }
}

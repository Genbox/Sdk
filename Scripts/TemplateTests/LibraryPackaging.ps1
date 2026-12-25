function Add-Extras {
    # Adds a second package that depends on the first one.
    param([string]$Library)
    $extras = Join-Path $library 'Src/Greeter.Extras'
    New-Item -ItemType Directory -Path $extras | Out-Null
    Copy-Item -LiteralPath (Join-Path $context.Fixtures 'Greeter.Extras.csproj'), (Join-Path $context.Fixtures 'Shout.cs') -Destination $extras
    Invoke-DotNet $library @('sln', 'Greeter.slnx', 'add', (Join-Path $extras 'Greeter.Extras.csproj')) | Out-Null
    Edit-BuildScript $library 'Package\.Library\("Genbox\.Greeter"\)' 'Package.Library("Genbox.Greeter"), Package.Library("Genbox.Greeter.Extras")'
    Invoke-DotNet $library @('restore', 'Greeter.slnx', '--force-evaluate') | Out-Null
    Save-Commit $Library 'Add Greeter.Extras'
}

function Test-LibraryPackaging {
    $library = New-Library
    Test-ReleaseChecks $library
    Add-Extras $library
    Test-SolutionConfiguration $library
    Test-SolutionPackaging $library
}

function Test-ReleaseChecks {
    param([string]$library)
    # Builder skips the check in a CI environment, where the checkout of a tag has no remote branches.
    $release = Invoke-Builder $library @('pack', '--configuration', 'Release', '--validate-release') -ExpectFailure -Local
    Assert-That ($release -match 'Push the commit first\.') 'A release of a commit that is on no remote branch fails before the build.'
    $release = Invoke-Builder $library @('pack', '--configuration', 'Release', '--validate-release', '--continuous-integration', '--property', 'PackageDescription=TODO', '--output', 'artifacts/release') -ExpectFailure
    Assert-That ($release -match 'replace the placeholder package description\.') "Builder rejects the placeholder description in the package manifest. Output:`n$release"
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
    } finally {
        Set-Content -LiteralPath $solution -NoNewline -Value $originalSolution
    }
}

function Test-SolutionPackaging {
    param([string]$library)
    # A wildcard selects the test projects, and one pack of the solution packs both libraries.
    Edit-BuildScript $library 'new Test\("Greeter\.Tests"\)' 'new Test("*.Tests")'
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
    Save-Commit $library 'Select the test projects with a wildcard'
    Invoke-Tool git @('-C', $library, 'update-ref', 'refs/remotes/origin/main', 'HEAD') | Out-Null
    $metadata = Invoke-Builder $library @('pack', '--configuration', 'Release', '--validate-release', '--output', 'artifacts/multi-release') -ExpectFailure
    Assert-That ($metadata -match 'Genbox\.Greeter\.Extras\..*\.nupkg: replace the placeholder package description\.') "Builder rejects the default description in the Extras package. Output:`n$metadata"
}

function Test-LibraryPublicApi {
    # From version 1, a packaged library needs its public API baselines. The tag makes MinVer say 1.0.0.
    $library = New-Library
    Add-Extras $library
    Invoke-Tool git @('-C', $library, 'tag', '--no-sign', '1.0.0') | Out-Null
    $solution = Join-Path $library 'Greeter.slnx'
    $build = 'build', $solution, '--configuration', 'Release'
    $untracked = Invoke-DotNet $library $build -ExpectFailure
    Assert-That ($untracked -match 'Version 1\.0\.0 requires public API tracking') "Version 1 without the baseline files fails the build. Output:`n$untracked"

    $script = Join-Path $context.Root 'Scripts/Update-PublicApi.ps1'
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
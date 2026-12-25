function Test-ConsoleApplication {
    # A name that already carries the prefix is not prefixed twice.
    $console = New-Repository genbox-app Genbox.Hello
    Invoke-DotNet $console @('build', 'Genbox.Hello.slnx', '--configuration', 'Release', '-p:ContinuousIntegrationBuild=true') | Out-Null
    Assert-Assembly $console Genbox.Hello
    Test-BannedSymbols $console
}

function Test-ConsoleTool {
    $tool = New-Repository genbox-app Runner @('--tests', 'true', '--pack', 'true', '--workflows', 'true') -Workflows Publish
    Invoke-Tool git @('-C', $tool, 'remote', 'add', 'origin', 'https://github.com/Genbox/Runner.git') | Out-Null
    Set-PackageMetadata $tool Runner
    # A .NET tool bundles a helper assembly without publishing a separate dependency package.
    $helper = New-Item -ItemType Directory -Path (Join-Path $tool 'Src/Runner.Core')
    Copy-Item -LiteralPath (Join-Path $context.Fixtures 'Runner.Core.csproj') -Destination $helper.FullName
    $toolProject = Join-Path $tool 'Src/Runner/Runner.csproj'
    $runner = Get-Content -LiteralPath $toolProject -Raw
    Set-Content -LiteralPath $toolProject -Value $runner.Replace('</Project>', '<ItemGroup><ProjectReference Include="../Runner.Core/Runner.Core.csproj" /></ItemGroup></Project>')
    Invoke-DotNet $tool @('sln', 'Runner.slnx', 'add', (Join-Path $helper.FullName 'Runner.Core.csproj')) | Out-Null
    Invoke-DotNet $tool @('restore', 'Runner.slnx', '--force-evaluate') | Out-Null
    Invoke-Builder $tool @('pack', '--configuration', 'Release', '--continuous-integration', '--validate-release') | Out-Null
    $toolPackages = @(Get-ChildItem -LiteralPath (Join-Path $tool 'artifacts') -Recurse -Filter 'Genbox.Runner.*.nupkg')
    Assert-That ($toolPackages.Count -eq 1) 'The tool packs as Genbox.Runner.'
    $package = Read-Package $toolPackages[0].FullName
    Assert-That (@($package.Entries -like 'tools/*/Genbox.Runner.Core.dll').Count -eq 1) 'The tool package includes the helper DLL.'
    Assert-That ((Invoke-Builder $tool @('update')) -match 'Everything is current\.') 'A new tool repository needs no update.'
}

function Test-WebApplication {
    $web = New-Repository genbox-app Portal @('--web', 'true', '--tests', 'true', '--pack', 'true', '--workflows', 'true') -Workflows CI
    Invoke-Builder $web @('test', '--configuration', 'Release', '--continuous-integration') | Out-Null
    Assert-Assembly $web Portal
}

function Test-BannedSymbols {
    param([string]$Console)
    # Check each call by line so one banned overload cannot mask a missing rule for another.
    $project = 'Src/Genbox.Hello/Genbox.Hello.csproj'
    $file = Join-Path $Console 'Src/Genbox.Hello/BannedCheck.cs'
    $source = Get-Content -LiteralPath (Join-Path $context.Fixtures 'BannedCheck.cs') -Raw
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
    } finally {
        Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
    }
}
function Test-PowerShellModule {
    # Builder packs the module with the pwsh on PATH. PowerShell 7.4 ships PSResourceGet 1.0, so it needs 7.5 or later, or an installed PSResourceGet 1.1.
    $resourceGet = Get-Module -ListAvailable -Name Microsoft.PowerShell.PSResourceGet | Where-Object Version -GE ([version]'1.1.0')
    if ($PSVersionTable.PSVersion -lt [version]'7.4' -or !$resourceGet) {
        Write-Warning 'Skipping the PowerShell module test: it needs PowerShell 7.4 or later with PSResourceGet 1.1 or later.'
        return
    }

    $repository = New-Repository genbox-library Shell @('--tests', 'false', '--examples', 'false', '--benchmarks', 'false', '--workflows', 'false')
    Invoke-Tool git @('-C', $repository, 'remote', 'add', 'origin', 'https://github.com/Genbox/Shell.git') | Out-Null
    Set-PackageMetadata $repository Shell
    # The Symbols rule compares the package sources with a public repository, which this one is not.
    Edit-BuildScript $repository 'Package\.Library\("Genbox\.Shell"\)' 'Package.PrivateLibrary("Genbox.Shell")'
    $folder = New-Item -ItemType Directory -Path (Join-Path $repository 'Misc/Genbox.Shell')
    $source = Join-Path $fixtures 'PowerShellModule'
    Copy-Item -LiteralPath (Join-Path $source 'Genbox.Shell.psd1'), (Join-Path $source 'Genbox.Shell.psm1') -Destination $folder.FullName
    Copy-Item -LiteralPath (Join-Path $source 'Test-Module.ps1') -Destination (Join-Path $repository 'Misc')
    Add-BuildAction $repository 'new PowerShellModule("Misc/Genbox.Shell/Genbox.Shell.psd1") { Projects = ["Shell"], SmokeTest = "Misc/Test-Module.ps1" }'
    Save-Commit $repository 'Add a PowerShell module'
    $output = Join-Path $repository 'artifacts/ci'
    $arguments = 'pack', '--configuration', 'Release', '--continuous-integration', '--output', 'artifacts/ci'

    # A version below 1 needs no public API baselines.
    Invoke-Tool git @('-C', $repository, 'tag', '--no-sign', '0.2.3') | Out-Null
    $release = Invoke-Builder $repository ($arguments + @('--validate-release', '--expected-version=0.2.3'))
    Assert-That ($release -match '\| Genbox\.Shell \| 0\.2\.3 \| \S+ \| 1 \| \d+ \| manifest, import, exports, smoke test, release metadata \| Yes \|') "The report lists the release module. Output:`n$release"
    $module = Join-Path $output 'powershell/packages/Genbox.Shell.0.2.3.nupkg'
    Assert-That (Test-Path -LiteralPath $module -PathType Leaf) 'The module package is in powershell/packages.'
    # The library package has the same ID, so the module must stay out of the folder that the NuGet publish action pushes.
    $library = Read-Package (Join-Path $output 'packages/Genbox.Shell.0.2.3.nupkg')
    Assert-That (($library.Entries -contains 'lib/netstandard2.0/Genbox.Shell.dll') -and ($library.Entries -notcontains 'Genbox.Shell.psd1')) 'packages/ holds only the NuGet package.'
    $metadata = (Read-Package $module).Metadata
    Assert-That ($metadata.id -ceq 'Genbox.Shell' -and $metadata.version -ceq '0.2.3') 'The module package has the module name and the release version.'

    $expanded = Join-Path $output 'expanded'
    [IO.Compression.ZipFile]::ExtractToDirectory($module, $expanded)
    $manifest = Join-Path $expanded 'Genbox.Shell.psd1'
    Assert-That ((Get-Content -LiteralPath $manifest -Raw) -match "ModuleVersion\s+= '0\.2\.3'" -and (Get-Content -LiteralPath $manifest -Raw) -notmatch 'Prerelease') 'The release manifest has the version and no prerelease label.'
    $greeting = Invoke-Tool pwsh @('-NoLogo', '-NoProfile', '-NonInteractive', '-Command', "Import-Module -Name '$manifest'; Get-Greeting -Name Ada")
    Assert-That ($greeting -match 'Hello, Ada!') "The module imports from the package and calls the library. Output:`n$greeting"

    Add-Content -LiteralPath (Join-Path $repository 'README.md') -Value 'Prerelease build'
    Save-Commit $repository 'Prepare the next prerelease'
    Invoke-Tool git @('-C', $repository, 'tag', '--no-sign', '0.2.4-alpha.1') | Out-Null
    $prerelease = Invoke-Builder $repository ($arguments + '--expected-version=0.2.4-alpha.1')
    Assert-That ($prerelease -match '\| Genbox\.Shell \| 0\.2\.4-alpha1 \| alpha1 \| .* \| No \(prerelease\) \|') "The report marks the prerelease module. Output:`n$prerelease"
    $packed = @(Get-ChildItem -LiteralPath (Join-Path $output 'powershell/packages') -File).Name
    Assert-That (($packed -join ',') -ceq 'Genbox.Shell.0.2.4-alpha1.nupkg') "The new pack replaces the module set. Found $($packed -join ', ')."
    $staged = Get-Content -LiteralPath (Join-Path $output 'powershell/modules/Genbox.Shell/Genbox.Shell.psd1') -Raw
    Assert-That ($staged -match "Prerelease = 'alpha1'" -and $staged -match '# Builder sets the version from the build\.') "The prerelease manifest keeps its comments and gets the label. Manifest:`n$staged"
}

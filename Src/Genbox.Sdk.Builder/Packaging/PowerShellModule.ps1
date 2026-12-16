#requires -Version 7.4
<#
.SYNOPSIS
Checks and packs a PowerShell module that Genbox.Sdk.Builder staged. Builder writes this script next to the staged module and runs it.
.DESCRIPTION
The script sets the version in the staged manifest and packs the module. It extracts the package into a clean folder,
checks the manifest, imports the module in a new session, compares exports, and runs the optional smoke test.
It edits the manifest as text, so its formatting and comments stay as they are.
#>
[CmdletBinding(DefaultParameterSetName = 'Pack')]
param(
    # The staged module folder. It is named after the module, like its manifest.
    [Parameter(Mandatory)][string]$Module,
    [Parameter(Mandatory, ParameterSetName = 'Pack')][string]$Version,
    [Parameter(ParameterSetName = 'Pack')][string]$Prerelease,
    [Parameter(Mandatory, ParameterSetName = 'Pack')][string]$Destination,
    [string]$SmokeTest,
    [Parameter(ParameterSetName = 'Pack')][switch]$Release,
    # Internal: imports the module in this new session and runs the smoke test.
    [Parameter(Mandatory, ParameterSetName = 'Import')][switch]$Import
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
# Builder logs the output, so it has no color codes. It adds lines that start with "error:" to its summary.
$PSStyle.OutputRendering = 'PlainText'
trap {
    [Console]::Error.WriteLine("error: $($_.Exception.Message)")
    [Console]::Error.WriteLine($_.InvocationInfo.PositionMessage)
    exit 1
}
$name = Split-Path -Leaf $Module
$manifest = Join-Path $Module "$name.psd1"

function Assert-Exports {
    # A list without wildcards must match what the module exports. A missing key or a wildcard exports whatever the module defines.
    param([hashtable]$Data, [string]$Key, [string[]]$Actual)
    if (!$Data.ContainsKey($Key)) { return }
    $declared = @($Data[$Key] | Where-Object { $_ })
    if ($declared | Where-Object { [WildcardPattern]::ContainsWildcardCharacters($_) }) { return }
    $missing = @($declared | Where-Object { $_ -notin $Actual })
    $extra = @($Actual | Where-Object { $_ -notin $declared })
    if ($missing.Count -gt 0 -or $extra.Count -gt 0) {
        throw "$manifest`: $Key lists $($declared -join ', '), but the module exports $($Actual -join ', ')."
    }
}

if ($Import) {
    $data = Import-PowerShellDataFile -LiteralPath $manifest
    $loaded = Import-Module -Name $manifest -PassThru -Force
    Assert-Exports $data 'FunctionsToExport' @($loaded.ExportedFunctions.Keys)
    Assert-Exports $data 'CmdletsToExport' @($loaded.ExportedCmdlets.Keys)
    Assert-Exports $data 'AliasesToExport' @($loaded.ExportedAliases.Keys)
    if ($SmokeTest) {
        # The smoke test runs like any script, without the strict mode of this one.
        Write-Host "Running the smoke test $SmokeTest"
        Set-StrictMode -Off
        $global:LASTEXITCODE = 0
        & $SmokeTest
        if ($LASTEXITCODE -ne 0) { throw "The smoke test $SmokeTest exited with code $LASTEXITCODE." }
    }
    return
}

$resourceGet = Get-Module -ListAvailable -Name Microsoft.PowerShell.PSResourceGet | Sort-Object Version -Descending | Select-Object -First 1
if (!$resourceGet -or $resourceGet.Version -lt [version]'1.1.0') {
    throw "Packing a PowerShell module needs Microsoft.PowerShell.PSResourceGet 1.1 or later for Compress-PSResource. Found: $(if ($resourceGet) { $resourceGet.Version } else { 'none' })."
}
Import-Module -Name Microsoft.PowerShell.PSResourceGet -MinimumVersion 1.1.0

# Update-PSModuleManifest would rewrite the file, and it fails on some valid manifests. Reading the result back catches a manifest that the edit missed.
$text = [IO.File]::ReadAllText($manifest) -replace "(\bModuleVersion\s*=\s*)'0\.0\.0'", "`${1}'$Version'"
if ($Prerelease) { $text = $text -replace '(\bPSData\s*=\s*@\{)', "`$1 Prerelease = '$Prerelease';" }
# The byte order mark makes Windows PowerShell read the file as UTF-8.
[IO.File]::WriteAllText($manifest, $text, [Text.Encoding]::UTF8)

$data = Import-PowerShellDataFile -LiteralPath $manifest
$gallery = if ($data['PrivateData'] -is [hashtable]) { $data['PrivateData']['PSData'] }
if ($data['ModuleVersion'] -cne $Version -or $gallery -isnot [hashtable] -or [string]$gallery['Prerelease'] -cne $Prerelease) {
    throw "$manifest`: set ModuleVersion = '0.0.0' and add a PrivateData.PSData hashtable without a Prerelease entry. Builder sets the version and the prerelease label."
}
$required = @('Author', 'Description')
if ($Release) { $required += 'GUID' }
$missing = @(
    foreach ($key in $required) { if ([string]::IsNullOrWhiteSpace([string]$data[$key])) { $key } }
    if ($Release) {
        foreach ($key in 'ProjectUri', 'LicenseUri', 'Tags') { if (!(@($gallery[$key]) -join '').Trim()) { "PrivateData.PSData.$key" } }
    }
)
if ($missing.Count -gt 0) { throw "$manifest`: missing required metadata: $($missing -join ', ')." }
if ($Release -and $text -cmatch 'TODO') { throw "$manifest`: replace the TODO placeholders before a release." }

# Imports and smoke tests may write files. Only run them against a disposable copy of the archive.
$temporary = [IO.Directory]::CreateTempSubdirectory()
try {
    if ([WildcardPattern]::ContainsWildcardCharacters($Module)) {
        $source = $temporary.CreateSubdirectory('source')
        Copy-Item -LiteralPath $Module -Destination $source.FullName -Recurse -Force
        $Module = Join-Path $source.FullName $name
    }

    $packageVersion = if ($Prerelease) { "$Version-$Prerelease" } else { $Version }
    $packages = $temporary.CreateSubdirectory('packages')
    Compress-PSResource -Path $Module -DestinationPath $packages.FullName
    $package = Join-Path $packages.FullName "$name.$packageVersion.nupkg"
    $expanded = Join-Path $temporary.FullName "expanded/$name"
    [IO.Compression.ZipFile]::ExtractToDirectory($package, $expanded)
    $tested = Test-ModuleManifest -Path (Join-Path $expanded "$name.psd1")
    if ($tested.Version -ne [version]$Version) { throw "$manifest`: Test-ModuleManifest reads version $($tested.Version), expected $Version." }

    # Import in a new session so the module's assemblies do not stay loaded.
    $arguments = @('-NoLogo', '-NoProfile', '-NonInteractive', '-File', $PSCommandPath, '-Import', '-Module', $expanded)
    if ($SmokeTest) { $arguments += @('-SmokeTest', $SmokeTest) }
    & ([Environment]::ProcessPath) @arguments
    if ($LASTEXITCODE -ne 0) { throw "Importing $name failed (exit code $LASTEXITCODE)." }

    [IO.File]::Move($package, (Join-Path $Destination ([IO.Path]::GetFileName($package))))
    Write-Host "Packed $name $packageVersion"
}
finally {
    $temporary.Delete($true)
}

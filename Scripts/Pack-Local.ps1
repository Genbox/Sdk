#requires -Version 7.2
<#
.SYNOPSIS
Packs the SDKs, Builder and templates with a unique local prerelease version.
.DESCRIPTION
With -Repository, replace global.json and update the local feed if the repository defines package sources.
Inherited sources stay unchanged. Builder restores the selected solution on the next build.
.PARAMETER Repository
Repository that should use the local build. Omit to create the packages only.
.PARAMETER Packages
Directory that receives the packages. Defaults to artifacts/packages in this repository.
.EXAMPLE
./Scripts/Pack-Local.ps1 -Repository ../MyLibrary
#>
[CmdletBinding()]
param(
    [string]$Repository,
    [string]$Packages
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$Packages = [IO.Path]::GetFullPath($(if ($Packages) { $Packages } else { Join-Path $root 'artifacts/packages' }), (Get-Location).Path)
$base = ([xml](Get-Content -LiteralPath (Join-Path $root 'Src/Sdk.Package.props') -Raw)).Project.PropertyGroup.GenboxSdkVersion
$version = "$base-local.$(Get-Date -AsUTC -Format yyyyMMddHHmmssfff).g$([guid]::NewGuid().ToString('N').Substring(0, 8))"

$localPins = Join-Path $root "artifacts/pins/$version/global.json"
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($localPins)) | Out-Null
. (Join-Path $PSScriptRoot 'LocalRepository.ps1')
Write-LocalPins (Join-Path $root 'global.json') $localPins $version

dotnet pack (Join-Path $root 'Genbox.Sdk.slnx') --configuration Release --output $Packages "-p:Version=$version" "-p:GenboxSdkPins=$localPins"
if ($LASTEXITCODE -ne 0) { throw "dotnet pack failed with exit code $LASTEXITCODE." }
Write-Host "Packed Genbox.Sdk $version to $Packages" -ForegroundColor Green

if ($Repository) {
    Set-LocalRepository $Repository $Packages $localPins
}

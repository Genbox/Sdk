#requires -Version 7.2
<#
.SYNOPSIS
Sets the NuGet packages and GitHub actions that this repository pins to their latest stable release.
.DESCRIPTION
NuGet packages include the SdkPackageReference items in the SDK targets, the package references in Builder and Roles.Tests,
and the YamlDotNet version of the template tests.
The SourceGenerator compiler reference stays pinned to its minimum supported Roslyn version.
The latest stable version is the highest listed version without a prerelease label on nuget.org.

GitHub actions: every "uses: owner/repository@<commit> # <tag>" line in .github and in the template workflows.
The latest stable version is the highest release with a version tag that is no draft or prerelease. The line gets
the commit of that tag.

The script warns when the Verify fee exemption that the SDK declares ends within three months.

The script prints what it changed. Review the result with git diff, then run dotnet Build.cs -- test and
./Scripts/Test-Templates.ps1: a new major version can need changes in the SDK.
The script asks GitHub through the GitHub CLI (gh), with the account gh is signed in to. It needs gh.
.PARAMETER WhatIf
List the updates without changing a file.
.EXAMPLE
./Scripts/Update-Versions.ps1 -WhatIf
#>
[CmdletBinding(SupportsShouldProcess)]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$utf8 = [Text.UTF8Encoding]::new($false)
$packages = @{}
$actions = @{}
$updates = [Collections.Generic.List[object]]::new()
$edits = [ordered]@{}

function Get-LatestPackage {
    param([string]$Id)

    if (!$packages.ContainsKey($Id)) {
        # The registration index holds the versions in ascending order, in pages that are inline or separate documents.
        $index = Invoke-RestMethod -Uri "https://api.nuget.org/v3/registration5-gz-semver2/$($Id.ToLowerInvariant())/index.json"
        $latest = $null
        for ($page = $index.items.Count - 1; $page -ge 0 -and !$latest; $page--) {
            $entries = $index.items[$page]
            if (!$entries.PSObject.Properties['items']) { $entries = Invoke-RestMethod -Uri $entries.'@id' }
            for ($leaf = $entries.items.Count - 1; $leaf -ge 0 -and !$latest; $leaf--) {
                $entry = $entries.items[$leaf].catalogEntry
                $listed = !$entry.PSObject.Properties['listed'] -or $entry.listed
                $version = ($entry.version -split '\+')[0]
                if ($listed -and $version -notmatch '-') { $latest = $version }
            }
        }
        if (!$latest) { throw "$Id has no stable version on nuget.org." }
        $packages[$Id] = $latest
    }
    return $packages[$Id]
}

function Invoke-GitHub {
    param([string]$Path)

    # The GitHub CLI makes the request with the account it is signed in to.
    if (!(Get-Command gh -ErrorAction Ignore)) { throw 'The GitHub CLI (gh) is required. Install it and sign in with "gh auth login".' }
    $response = gh api "repos/$Path" 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { throw "gh api repos/$Path failed: $($response.Trim())" }
    return $response | ConvertFrom-Json
}

function ConvertTo-ActionVersion {
    # A version tag such as v4, v4.2, 1.0.0 or v1.0.0, with or without the v that Genbox/.github omits. Anything else is $null.
    param([string]$Name)

    if ($Name -notmatch '^v?(\d+(\.\d+){0,2})$') { return $null }
    return [version](($Matches[1] + '.0.0') -replace '^(\d+\.\d+\.\d+).*', '$1')
}

function Get-LatestAction {
    param([string]$Repository, [string]$CurrentTag, [string]$CurrentCommit)

    if (!$actions.ContainsKey($Repository)) {
        # A repository can publish other releases next to its action versions, so only version tags count.
        $releases = Invoke-GitHub "$Repository/releases?per_page=100"
        $release = $releases | Where-Object { !$_.draft -and !$_.prerelease -and (ConvertTo-ActionVersion $_.tag_name) } |
            Sort-Object { ConvertTo-ActionVersion $_.tag_name } -Descending | Select-Object -First 1
        if ($release) {
            # A pin that already names the latest tag keeps its commit. Otherwise the commits endpoint resolves the tag, also an annotated one.
            $commit = if ($release.tag_name -eq $CurrentTag) { $CurrentCommit } else { (Invoke-GitHub "$Repository/commits/$($release.tag_name)").sha }
            $actions[$Repository] = [pscustomobject]@{ Tag = $release.tag_name; Commit = $commit }
        }
        else {
            # A repository without releases may still move a major version tag. The commit of the tag decides, not its name.
            $tag = Invoke-GitHub "$Repository/tags?per_page=100" | Where-Object { ConvertTo-ActionVersion $_.name } |
                Sort-Object { ConvertTo-ActionVersion $_.name } -Descending | Select-Object -First 1
            if (!$tag) { throw "$Repository has no stable release or version tag." }
            $actions[$Repository] = [pscustomobject]@{ Tag = $tag.name; Commit = $tag.commit.sha }
        }
    }
    return $actions[$Repository]
}

function Add-FileUpdate {
    # Finish every lookup before writing the first file. Decode the BOM as part of the text so it survives the edit.
    param([string]$Path, [regex]$Pattern, [scriptblock]$Evaluator)

    $original = $utf8.GetString([IO.File]::ReadAllBytes($Path))
    $updated = $Pattern.Replace($original, [Text.RegularExpressions.MatchEvaluator]$Evaluator)
    if ($updated -cne $original) {
        $edits[$Path] = $updated
    }
}

function Add-Update {
    param([string]$Kind, [string]$Name, [string]$Current, [string]$Latest)

    if (!($updates | Where-Object { $_.Name -eq $Name -and $_.Current -eq $Current })) {
        $updates.Add([pscustomobject]@{ Kind = $Kind; Name = $Name; Current = $Current; Latest = $Latest })
    }
}

$package = {
    param($match)
    $id = $match.Groups['id'].Value
    # Raising the compiler reference also raises the minimum Visual Studio version that can load a generator.
    if ($id -eq 'Microsoft.CodeAnalysis.CSharp') { return $match.Value }

    $current = $match.Groups['version'].Value
    $latest = Get-LatestPackage $id
    if ($latest -eq $current) { return $match.Value }
    Add-Update 'NuGet' $id $current $latest
    return $match.Groups['before'].Value + $latest + $match.Groups['after'].Value
}

$action = {
    param($match)
    $repository = $match.Groups['repository'].Value
    $latest = Get-LatestAction $repository $match.Groups['tag'].Value $match.Groups['commit'].Value
    if ($latest.Commit -eq $match.Groups['commit'].Value) { return $match.Value }
    Add-Update 'Action' $repository $match.Groups['tag'].Value $latest.Tag
    return "$($match.Groups['before'].Value)@$($latest.Commit) # $($latest.Tag)"
}

$directories = @(
    Join-Path $root 'Src/Core'
    Get-ChildItem -LiteralPath (Join-Path $root 'Src') -Directory -Filter 'Genbox.Sdk.*' |
        ForEach-Object { Join-Path $_.FullName 'Sdk' } | Where-Object { Test-Path -LiteralPath $_ }
)
$targets = Get-ChildItem -LiteralPath $directories -File | Where-Object Extension -In '.props', '.targets'
foreach ($file in $targets) {
    Add-FileUpdate $file.FullName '(?<before><SdkPackageReference Include="(?<id>[^"]+)" Version=")(?<version>[^"]+)(?<after>")' $package
}

foreach ($project in 'Genbox.Sdk.Builder', 'Genbox.Sdk.Roles.Tests') {
    Add-FileUpdate (Join-Path $root "Src/$project/$project.csproj") '(?<before><PackageReference Include="(?<id>[^"]+)" Version=")(?<version>[^"]+)(?<after>")' $package
}

Add-FileUpdate (Join-Path $root 'Scripts/TemplateTests/Workflows.ps1') "(?<before>\`$version = ')(?<version>[^']+)(?<after>' # (?<id>YamlDotNet))" $package

$workflows = @(Get-ChildItem -LiteralPath (Join-Path $root '.github') -Recurse -File -Include *.yml, *.yaml) +
    @(Get-ChildItem -LiteralPath (Join-Path $root 'Src/Genbox.Sdk.Templates/Content') -Recurse -File -Force -Include *.yml, *.yaml)
foreach ($file in $workflows) {
    Add-FileUpdate $file.FullName '(?<before>uses:\s*(?<repository>[\w.-]+/[\w.-]+)(?:/[^@\s]+)?)@(?<commit>[0-9a-f]{40}) # (?<tag>\S+)' $action
}

# The SDK declares an exemption from the Verify maintenance fee that ends with a month. Verify fails the build after it.
$role = [xml](Get-Content -LiteralPath (Join-Path $root 'Src/Core/Sdk.targets') -Raw)
$exemption = $role.SelectSingleNode('/Project/Target[@Name="_GenboxDefaultVerifyExemption"]/PropertyGroup/Verify_SponsorshipExemptionUntil')
if ($exemption) {
    $month = $exemption.InnerText
    $end = [datetime]::ParseExact($month, 'yyyy-MM', [cultureinfo]::InvariantCulture).AddMonths(1)
    if ($end -lt (Get-Date).AddMonths(3)) {
        Write-Warning "The Verify exemption in Src/Core/Sdk.targets ends with $month. Renew the month if the exemption still applies, and release the SDK."
    }
}
if ($edits.Count -eq 0) {
    Write-Host 'Everything is current.'
    return
}

$updates | Sort-Object Kind, Name | Format-Table -AutoSize | Out-String | Write-Host
$paths = $edits.Keys | ForEach-Object { [IO.Path]::GetRelativePath($root, $_) }
if (!$PSCmdlet.ShouldProcess(($paths -join ', '), 'Update versions and refresh affected lock files')) { return }

foreach ($path in $edits.Keys) { [IO.File]::WriteAllText($path, $edits[$path], $utf8) }

if ($updates | Where-Object Kind -eq 'NuGet') {
    Write-Host 'Refreshing the lock files.'
    dotnet restore (Join-Path $root 'Genbox.Sdk.slnx') --force-evaluate --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw 'The restore with the new versions failed. Undo the changes with git restore.' }
}
Write-Host 'Review the changes with git diff, then run dotnet Build.cs -- test and ./Scripts/Test-Templates.ps1.'

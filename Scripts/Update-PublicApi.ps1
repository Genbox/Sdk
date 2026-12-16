#requires -Version 7.2
<#
.SYNOPSIS
Regenerates the PublicAPI.Unshipped.txt files of a repository.
.DESCRIPTION
dotnet format keeps stale entries, so the script empties the unshipped files first and records the whole API again.
It keeps the shipped files and the *REMOVED* entries. Review the result with git diff.
.PARAMETER Repository
Root of the repository. Defaults to the current directory.
.PARAMETER Name
Projects to regenerate, such as MyLibrary. Creates missing files. Defaults to every project under Src that has the files.
.EXAMPLE
../Sdk/Scripts/Update-PublicApi.ps1
.EXAMPLE
../Sdk/Scripts/Update-PublicApi.ps1 -Name MyLibrary
#>
[CmdletBinding()]
param(
    [string]$Repository = '.',
    [string[]]$Name
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$source = Join-Path (Resolve-Path -LiteralPath $Repository).Path 'Src'
$directories = if ($Name) { $Name | ForEach-Object { Join-Path $source $_ } }
    else { Get-ChildItem -Path "$source/*/PublicAPI.Unshipped.txt" | ForEach-Object DirectoryName }
if (!$directories) { throw "No PublicAPI.Unshipped.txt under $source. Pass -Name to create the files of a library." }

foreach ($directory in $directories) {
    $project = Join-Path $directory "$(Split-Path -Leaf $directory).csproj"
    if (!(Test-Path -LiteralPath $project)) { throw "$project does not exist." }
    foreach ($file in 'PublicAPI.Shipped.txt', 'PublicAPI.Unshipped.txt') {
        $path = Join-Path $directory $file
        if (!(Test-Path -LiteralPath $path)) { [IO.File]::WriteAllText($path, "#nullable enable`n") }
    }
    dotnet restore $project --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw "Restoring $project failed." }
}

$directories | ForEach-Object -ThrottleLimit 4 -Parallel {
    $ErrorActionPreference = 'Stop'
    $directory = $_
    $library = Split-Path -Leaf $directory

    function Invoke-DotNet([string[]]$Arguments, [string]$Framework) {
        # dotnet format silently changes nothing when the project path mixes slashes, so run it next to the project.
        $info = [Diagnostics.ProcessStartInfo]@{ FileName = 'dotnet'; WorkingDirectory = $directory; RedirectStandardOutput = $true }
        $Arguments | ForEach-Object { $info.ArgumentList.Add($_) }
        # dotnet format has no framework option, but MSBuild also reads the property from the environment.
        if ($Framework) { $info.Environment['TargetFramework'] = $Framework }
        $process = [Diagnostics.Process]::Start($info)
        $output = $process.StandardOutput.ReadToEnd()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw "$($library): dotnet $Arguments failed.`n$output" }
        return $output
    }

    function Read-Entries([string]$File) {
        [IO.File]::ReadAllLines($File) | Where-Object { $_ -and $_ -ne '#nullable enable' }
    }

    $properties = (Invoke-DotNet @('msbuild', "$library.csproj", '-getProperty:TargetFramework', '-getProperty:TargetFrameworks') | ConvertFrom-Json).Properties
    $frameworks = @("$($properties.TargetFrameworks)" -split ';' | ForEach-Object Trim | Where-Object { $_ })
    if (!$frameworks) { $frameworks = @($properties.TargetFramework) }

    # A framework can have its own files on top of the shared ones. Record the shared API first, so those get only the difference.
    $runs = $frameworks | ForEach-Object {
        $items = (Invoke-DotNet @('msbuild', "$library.csproj", '-getItem:AdditionalFiles') $_ | ConvertFrom-Json).Items.AdditionalFiles
        $files = @($items | ForEach-Object FullPath | Where-Object { [IO.Path]::GetFileName($_) -eq 'PublicAPI.Unshipped.txt' } | Sort-Object -Unique)
        [pscustomobject]@{ Framework = $_; Files = $files }
    } | Sort-Object { $_.Files.Count } -Stable
    $files = @($runs | ForEach-Object Files | Sort-Object -Unique)
    if (!$files) {
        Write-Warning "$library does not track its public API. Check IsPackable, IncludeAnalyzers and EnablePublicApiTracking."
        return
    }

    $before = @($files | ForEach-Object { Read-Entries $_ })
    foreach ($file in $files) {
        $removed = @(Read-Entries $file | Where-Object { $_.StartsWith('*REMOVED*') })
        [IO.File]::WriteAllText($file, ((@('#nullable enable') + $removed) -join "`n") + "`n")
    }
    foreach ($run in $runs) {
        Invoke-DotNet @('format', 'analyzers', "$library.csproj", '--diagnostics', 'RS0016', '--include-generated', '--no-restore') $run.Framework | Out-Null
    }

    $after = @($files | ForEach-Object { Read-Entries $_ })
    if ($before -and !$after) { throw "$($library): dotnet format recorded nothing. Restore the files with Git and check that the project builds." }
    $changes = @(Compare-Object $before $after)
    $added = @($changes | Where-Object SideIndicator -eq '=>').Count
    Write-Host "$($library): $($after.Count) entries, $added added, $($changes.Count - $added) removed"
}

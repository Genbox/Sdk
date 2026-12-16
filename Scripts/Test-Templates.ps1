#requires -Version 7.2
<#
.SYNOPSIS
Packs the SDK, the Builder, and the templates, then generates a repository from each template and builds it.
.DESCRIPTION
The test uses its own SDK artifacts directory, NuGet cache, .NET CLI home, and template hive in a temporary directory, so it reads the packages
it just built and leaves the machine's caches alone. It needs Git and network access to nuget.org.
The benchmark smoke test runs one named case with the BenchmarkDotNet dry job.
The PowerShell module test needs PowerShell 7.4 or later with PSResourceGet 1.1 or later (PowerShell 7.5 ships it), and is skipped without them.
.PARAMETER Packages
Optional directory to receive the tested packages after all cases pass. Other versions are preserved.
.PARAMETER ValidateWorkflowPins
Check generated and SDK calls against the published Genbox/.github files at their exact commit SHAs.
.PARAMETER Keep
Keep the temporary directory with the generated repositories.
.EXAMPLE
./Scripts/Test-Templates.ps1 -Keep
#>
[CmdletBinding()]
param(
    [string]$Packages,
    [switch]$ValidateWorkflowPins,
    [switch]$Keep
)

Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression.FileSystem
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$work = Join-Path ([IO.Path]::GetTempPath()) ('genbox-sdk-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$fixtures = Join-Path $PSScriptRoot 'Fixtures'
$repositories = Join-Path $work 'r'
$hive = Join-Path $work 'hive'
$sdkFeed = Join-Path $work 'packages'
$version = ([xml](Get-Content -LiteralPath (Join-Path $root 'Src/Sdk.Package.props') -Raw)).Project.PropertyGroup.GenboxSdkVersion
. (Join-Path $PSScriptRoot 'TemplateTools.ps1')

. (Join-Path $PSScriptRoot 'TemplateTests/Common.ps1')
. (Join-Path $PSScriptRoot 'TemplateTests/Workflows.ps1')
. (Join-Path $PSScriptRoot 'TemplateTests/Library.ps1')
. (Join-Path $PSScriptRoot 'TemplateTests/SourceGenerator.ps1')
. (Join-Path $PSScriptRoot 'TemplateTests/PowerShellModule.ps1')
. (Join-Path $PSScriptRoot 'TemplateTests/Application.ps1')

# Only clean up a directory this invocation created.
New-Item -ItemType Directory -Path $work | Out-Null
try {
    New-Item -ItemType Directory -Path $repositories, $hive, $sdkFeed | Out-Null
    $yaml = Initialize-WorkflowTests
    $workflowDocuments = [Collections.Generic.List[object]]::new()
    $tested = Install-Templates
    Test-MultiTargetLibrary
    Test-PowerShellModule
    Test-SourceGenerator
    Test-MinimalGenerator
    Test-Library
    Test-MinimalLibrary
    Test-ConsoleApplication
    Test-ConsoleTool
    Test-WebApplication
    Test-TemplateNaming

    if ($ValidateWorkflowPins) {
        foreach ($file in Get-ChildItem -LiteralPath "$root/.github/workflows" -Filter *.yml) {
            $workflowDocuments.Add((Read-Workflow $file.FullName))
        }
        $help = Invoke-Builder (Join-Path $repositories 'Greetings') @('--help')
        $commands = [regex]::Matches($help, '(?m)^ +([a-z-]+) +--help\b') | ForEach-Object { $_.Groups[1].Value }
        Assert-That ('test' -in $commands) 'Could not read the packaged Builder commands.'
        Assert-WorkflowContracts $workflowDocuments $commands
    }

    if ($Packages) {
        New-Item -ItemType Directory -Path $Packages -Force | Out-Null
        Copy-Item -LiteralPath $tested -Destination $Packages
    }

    Write-Host "`nAll template tests passed." -ForegroundColor Green
}
finally {
    if ($Keep) {
        Write-Host "Kept $work"
    }
    elseif (Test-Path -LiteralPath $work) {
        # Build servers started by the test can hold files for a moment.
        dotnet build-server shutdown 2>&1 | Out-Null
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    }
}

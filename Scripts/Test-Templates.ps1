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
$sources = @(Join-Path $PSScriptRoot 'TemplateTools.ps1') + (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'TemplateTests') -Filter *.ps1).FullName
. (Join-Path $PSScriptRoot 'SdkVersion.ps1')
foreach ($source in $sources) { . $source }

# The helpers read this object. Each test group gets a copy with its own repositories directory.
$context = [pscustomobject]@{
    Root         = $root
    Work         = $work
    Fixtures     = Join-Path $PSScriptRoot 'Fixtures'
    Hive         = Join-Path $work 'hive'
    Feed         = Join-Path $work 'packages'
    Repositories = Join-Path $work 'r'
    Version      = Get-SdkVersion $root
    Workflows    = [Collections.Concurrent.ConcurrentBag[object]]::new()
}

# The groups share only the packages and the caches, so they run in any order.
$groups = @(
    'Test-LibraryPipeline', 'Test-LibraryPackaging', 'Test-LibraryPublicApi', 'Test-LibraryAnalyzers', 'Test-RepositoryUpdate'
    'Test-MultiTargetLibrary', 'Test-MinimalLibrary', 'Test-PowerShellModule', 'Test-SourceGenerator', 'Test-MinimalGenerator'
    'Test-ConsoleApplication', 'Test-ConsoleTool', 'Test-WebApplication', 'Test-TemplateNaming'
)

# A group that is missing from the list would never run. The other Test- functions are parts that a group calls.
$syntax = foreach ($source in $sources) { [Management.Automation.Language.Parser]::ParseFile($source, [ref]$null, [ref]$null) }
$defined = $syntax.FindAll({ $args[0] -is [Management.Automation.Language.FunctionDefinitionAst] }, $true).Name -like 'Test-*'
$called = $syntax.FindAll({ $args[0] -is [Management.Automation.Language.CommandAst] }, $true).ForEach({ $_.GetCommandName() })
$unused = $defined | Where-Object { $_ -notin $groups -and $_ -notin $called }
if ($unused) { throw "Add these template tests to the groups in Test-Templates.ps1: $($unused -join ', ')." }

$jobs = @()

# Only clean up a directory this invocation created.
New-Item -ItemType Directory -Path $work | Out-Null
try {
    New-Item -ItemType Directory -Path $context.Repositories, $context.Hive, $context.Feed | Out-Null
    Initialize-WorkflowTests
    $tested = Install-Templates

    # Each build already uses several cores.
    $limit = [int][Math]::Clamp([Environment]::ProcessorCount / 4, 2, 4)
    $jobs = foreach ($index in 0..($groups.Count - 1)) {
        # Copy before starting the job, because PowerShell objects are not thread-safe.
        $copy = $context.PSObject.Copy()
        # A number keeps the paths short enough for Windows.
        $copy.Repositories = Join-Path $context.Repositories $index
        New-Item -ItemType Directory -Path $copy.Repositories | Out-Null
        Start-ThreadJob -Name $groups[$index] -ThrottleLimit $limit -ArgumentList $groups[$index], $copy, $sources -ScriptBlock {
            param([string]$Group, $Context, [string[]]$Sources)
            Set-StrictMode -Version Latest
            $ErrorActionPreference = 'Stop'
            foreach ($source in $Sources) { . $source }
            $clock = [Diagnostics.Stopwatch]::StartNew()
            & $Group
            Write-Host "$Group passed in $([int]$clock.Elapsed.TotalSeconds) s." -ForegroundColor Green
        }
    }
    # Print the output of one group at a time, and let every group finish before failing.
    $failed = foreach ($job in $jobs) {
        try { Receive-Job -Job $job -Wait | Out-Host }
        catch {
            Write-Host "$($job.Name) failed: $_`n$($_.ScriptStackTrace)" -ForegroundColor Red
            $job.Name
        }
    }
    if ($failed) { throw "Failed template tests: $($failed -join ', ')." }

    if ($ValidateWorkflowPins) {
        foreach ($file in Get-ChildItem -LiteralPath (Join-Path $root '.github/workflows') -Filter *.yml) {
            $context.Workflows.Add((Read-Workflow $file.FullName))
        }
        $help = Invoke-Builder (New-Repository genbox-app Pins) @('--help')
        $commands = [regex]::Matches($help, '(?m)^ +([a-z-]+) +--help\b') | ForEach-Object { $_.Groups[1].Value }
        Assert-That ('test' -in $commands) 'Could not read the packaged Builder commands.'
        Assert-WorkflowContracts $context.Workflows $commands
    }

    if ($Packages) {
        New-Item -ItemType Directory -Path $Packages -Force | Out-Null
        Copy-Item -LiteralPath $tested -Destination $Packages
    }

    Write-Host "`nAll template tests passed." -ForegroundColor Green
} finally {
    $jobs | Remove-Job -Force
    if ($Keep) {
        Write-Host "Kept $work"
    } elseif (Test-Path -LiteralPath $work) {
        # Build servers started by the test can hold files for a moment.
        dotnet build-server shutdown 2>&1 | Out-Null
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    }
}

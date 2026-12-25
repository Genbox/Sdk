# Tools started by the template tests share only the cache and CLI home of this test run.
function Invoke-Tool {
    param([string]$Command, [string[]]$Arguments, [switch]$ExpectFailure, [string]$Directory = (Get-Location).Path, [switch]$Local)

    Write-Host "> $Command $($Arguments -join ' ')" -ForegroundColor DarkGray
    $start = [Diagnostics.ProcessStartInfo]::new($Command)
    $start.WorkingDirectory = $Directory
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }

    # Git hooks can redirect even git -C and the Git processes launched by Builder to the caller's repository.
    foreach ($key in @($start.Environment.Keys -like 'GIT_*')) { [void]$start.Environment.Remove($key) }
    $start.Environment['GIT_CONFIG_GLOBAL'] = Join-Path $context.Work 'empty.gitconfig'
    $start.Environment['GIT_CONFIG_NOSYSTEM'] = '1'
    $start.Environment['GIT_CEILING_DIRECTORIES'] = $context.Work
    $start.Environment['NUGET_PACKAGES'] = Join-Path $context.Work 'nuget'
    $start.Environment['DOTNET_CLI_HOME'] = Join-Path $context.Work 'home'
    # A new CLI home otherwise adds its tools directory to the user's PATH permanently.
    $start.Environment['DOTNET_ADD_GLOBAL_TOOLS_TO_PATH'] = 'false'
    $start.Environment['DOTNET_NOLOGO'] = 'true'
    # Runs the command as on a developer machine, also when CI runs these tests.
    if ($Local) { foreach ($key in 'GITHUB_ACTIONS', 'CI') { [void]$start.Environment.Remove($key) } }

    $process = [Diagnostics.Process]::Start($start)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $process.WaitForExit()
        $output = ($stdout.Result + $stderr.Result).TrimEnd()
        $failed = $process.ExitCode -ne 0
        if ($failed -ne $ExpectFailure.IsPresent) {
            Write-Host $output
            throw "$Command $($Arguments[0]) $(if ($failed) { "failed with exit code $($process.ExitCode)" } else { 'succeeded, but a failure was expected' })."
        }
        return $output
    } finally { $process.Dispose() }
}

function Invoke-DotNet {
    param([string]$Repository, [string[]]$Arguments, [switch]$ExpectFailure, [switch]$Local)
    # The current directory determines which global.json dotnet uses.
    return Invoke-Tool dotnet $Arguments -Directory $Repository -ExpectFailure:$ExpectFailure -Local:$Local
}

function Save-Commit {
    param([string]$Repository, [string]$Message)
    # Git resolves its working directory, including Windows short names, before reporting the relative root.
    $top = Invoke-Tool git @('-C', $Repository, 'rev-parse', '--path-format=relative', '--show-toplevel')
    if ($top -notin '.', './') { throw "Expected a repository rooted at $Repository, got $top." }
    Invoke-Tool git @('-C', $Repository, 'add', '--all') | Out-Null
    Invoke-Tool git @('-C', $Repository, '-c', 'user.name=Template test', '-c', 'user.email=test@example.invalid', '-c', 'core.autocrlf=false', 'commit', '--no-gpg-sign', '--quiet', '--message', $Message) | Out-Null
}

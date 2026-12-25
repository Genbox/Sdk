function Test-LibraryAnalyzers {
    # The rules of each role on its own kind of code, and Verify in the test project.
    $library = New-Library
    Test-BenchmarkAnalyzers $library
    Test-TestAnalyzers $library
    Test-ConfigureAwait $library
    Test-Verify $library
}

function Test-BenchmarkAnalyzers {
    param([string]$Library)
    $project = 'Src/Greeter.Benchmarks/Greeter.Benchmarks.csproj'
    $file = Join-Path $Library 'Src/Greeter.Benchmarks/ComparisonBenchmarks.cs'
    $build = @('build', $Project, '--no-restore', '--configuration', 'Release', '-p:ContinuousIntegrationBuild=true')
    try {
        # Deliberately measure alternatives that optimization rules would normally rewrite.
        Copy-Item -LiteralPath (Join-Path $context.Fixtures 'ComparisonBenchmarks.cs') -Destination $file
        Invoke-DotNet $Library $build | Out-Null

        # A benchmark with a parameter still needs an argument source.
        Add-Content -LiteralPath $file -Value 'public class InvalidBenchmarks { [Benchmark] public int MissingArguments(int value) => value; }'
        $invalid = Invoke-DotNet $Library $build -ExpectFailure
        Assert-That ($invalid -match 'error BDN1400') "BenchmarkDotNet rejects missing arguments. Output:`n$invalid"
    } finally {
        Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
    }
}

function Test-TestAnalyzers {
    param([string]$Library)
    $file = Join-Path $Library 'Src/Greeter.Tests/TheoryCases.cs'
    try {
        # A public theory needs a public parameter type, which CA1515 would reject. An internal theory reads
        # internal MemberData, which xUnit1016 would reject.
        Copy-Item -LiteralPath (Join-Path $context.Fixtures 'TheoryCases.cs') -Destination $file
        # xUnit reports an internal MemberData property as a run-time failure, so run the internal theory too.
        $run = Invoke-DotNet $Library @('test', '--project', 'Src/Greeter.Tests/Greeter.Tests.csproj', '--no-restore', '--configuration', 'Release', '--property:ContinuousIntegrationBuild=true', '--filter-method', '*Create_WithInternalCase_IncludesName')
        Assert-That ($run -match 'succeeded: 1\b' -and $run -match 'failed: 0\b') "The internal theory reads its internal MemberData method. Output:`n$run"
    } finally {
        Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
    }
}

function Test-ConfigureAwait {
    param([string]$Library)
    $project = Join-Path $Library 'Src/Greeter/Greeter.csproj'
    $awaiting = Join-Path $Library 'Src/Greeter/AwaitCheck.cs'
    $source = Get-Content -LiteralPath (Join-Path $context.Fixtures 'AwaitCheck.cs') -Raw
    $build = 'build', $Project, '--configuration', 'Debug'
    try {
        Set-Content -LiteralPath $awaiting -NoNewline -Value $source
        $missing = Invoke-DotNet $Library $build -ExpectFailure
        Assert-That ($missing -match 'error CA2007') "Awaiting without ConfigureAwait fails the Library build with CA2007. Output:`n$missing"
        Set-Content -LiteralPath $awaiting -NoNewline -Value $source.Replace('await task;', 'await task.ConfigureAwait(false);')
        Invoke-DotNet $Library $build | Out-Null
    } finally {
        Remove-Item -LiteralPath $awaiting -Force -ErrorAction SilentlyContinue
    }
}

function Test-Verify {
    param([string]$library)
    # Enabling Verify changes the dependency graph. CI must reject the old lock before the explicit refresh.
    $arguments = 'test', '--configuration', 'Debug', '--property', 'IncludeVerify=true'
    $locked = Invoke-Builder $library ($arguments + '--continuous-integration') -ExpectFailure
    Assert-That ($locked -match 'NU1004') "CI rejects a stale lock file. Output:`n$locked"
    Invoke-DotNet $library @('restore', 'Greeter.slnx', '--force-evaluate', '--property:IncludeVerify=true') | Out-Null
    $withVerify = Invoke-Builder $library $arguments
    Assert-TestResult $withVerify 'Greeter.Tests' 2

    # Verify checks the managed .editorconfig and .gitattributes only once snapshots exist.
    $snapshots = foreach ($extension in 'txt', 'json', 'xml', 'bin') {
        Join-Path $library "Src/Greeter.Tests/Snapshot.verified.$extension"
    }
    try {
        foreach ($snapshot in $snapshots) { Set-Content -LiteralPath $snapshot -NoNewline -Value 'x' }
        $withSnapshots = Invoke-Builder $library $arguments
        Assert-TestResult $withSnapshots 'Greeter.Tests' 2
    } finally {
        Remove-Item -LiteralPath $snapshots -Force -ErrorAction SilentlyContinue
    }
}
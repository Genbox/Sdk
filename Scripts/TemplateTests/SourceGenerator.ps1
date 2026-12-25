function Test-SourceGenerator {
    # Build consumers through analyzer project references, then run an independent package consumer.
    $generator = New-Repository genbox-generator Greetings @('--benchmarks', 'true') -Workflows Publish
    Set-PackageMetadata $generator Greetings
    Save-Commit $generator 'Set package metadata'
    Invoke-Tool git @('-C', $generator, 'remote', 'add', 'origin', 'https://github.com/Genbox/Greetings.git') | Out-Null
    Invoke-Tool git @('-C', $generator, 'tag', '--no-sign', '1.0.0') | Out-Null
    $pack = Invoke-Builder $generator @('pack', '--coverage', '--configuration', 'Release', '--continuous-integration', '--validate-release', '--expected-version', '1.0.0', '--output', 'artifacts/ci')
    Assert-TestResult $pack 'Greetings.Tests' 1
    Assert-That ($pack -match 'Genbox\.Greetings \| 1\.0\.0 \| C# analyzer') 'Builder identifies the analyzer package.'
    $feed = Join-Path $generator 'artifacts/ci/packages'
    $package = Read-Package (Join-Path $feed 'Genbox.Greetings.1.0.0.nupkg')
    $dlls = @($package.Entries -like '*.dll')
    Assert-That ($dlls.Count -eq 1 -and $dlls[0] -ceq 'analyzers/dotnet/cs/Genbox.Greetings.dll') "Unexpected generator assemblies: $dlls"
    Assert-That (@($package.Entries -ceq 'analyzers/dotnet/cs/Genbox.Greetings.pdb').Count -eq 1) 'The generator ships its PDB alongside the DLL.'
    $metadata = $package.Metadata
    Assert-That ($metadata.developmentDependency -eq 'true' -and !$metadata.SelectSingleNode(".//*[local-name()='dependency']")) 'The generator has no public dependencies.'
    Test-GeneratorConsumer $feed
}

function Test-GeneratorConsumer {
    param([string]$Feed)
    $consumer = Join-Path $context.Repositories 'GeneratorConsumer'
    New-Item -ItemType Directory -Path $consumer | Out-Null
    Copy-Item -LiteralPath (Join-Path $context.Root 'global.json'), (Join-Path $context.Fixtures 'Consumer.csproj') -Destination $consumer
    Set-Content -LiteralPath (Join-Path $consumer 'Program.cs') -Value 'System.Console.WriteLine(Genbox.Greetings.Greeting.Create("Ada"));'
    # A user-level source mapping can exclude the temporary local feed.
    $config = Join-Path $consumer 'nuget.config'
    Set-Content -LiteralPath $config -Value '<configuration />'
    Invoke-DotNet $consumer @('restore', '--configfile', $config, '--source', $Feed) | Out-Null
    $greeting = Invoke-DotNet $consumer @('run', '--no-restore', '--configuration', 'Release')
    Assert-That ($greeting -match 'Hello, Ada!') "The NuGet consumer runs the generated code. Output:`n$greeting"
    Assert-That (!(Test-Path -LiteralPath (Join-Path $consumer 'bin/Release/net10.0/Genbox.Greetings.dll'))) 'The generator stays out of runtime output.'
}

function Test-MinimalGenerator {
    $internal = New-Repository genbox-generator InternalGenerator @('--tests', 'false', '--examples', 'false', '--pack', 'false', '--workflows', 'false')
    Invoke-DotNet $internal @('build', 'InternalGenerator.slnx', '--configuration', 'Release', '--no-restore') | Out-Null
    Assert-Assembly $internal InternalGenerator -Framework netstandard2.0
}

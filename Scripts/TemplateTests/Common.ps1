function Invoke-Builder {
    param([string]$Repository, [string[]]$Arguments, [switch]$ExpectFailure, [switch]$Local)
    return Invoke-DotNet $Repository (@('Build.cs', '--') + $Arguments) -ExpectFailure:$ExpectFailure -Local:$Local
}

function Assert-That {
    param([bool]$Condition, [string]$Message)
    if (!$Condition) { throw "Assertion failed: $Message" }
}

function Assert-TestResult {
    param([string]$Report, [string]$Project, [int]$Count)
    $row = "$([regex]::Escape($Project))\.csproj \| \w+ \| [^|]+ \| $Count \| $Count \| 0 \| 0 \|"
    Assert-That ($Report -match $row) "Expected $Count passing tests in $Project. Output:`n$Report"
}

function Read-Package {
    param([string]$Path)
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $manifest = $archive.Entries | Where-Object FullName -Like '*.nuspec' | Select-Object -First 1
        $stream = $manifest.Open()
        $nuspec = [xml]::new()
        try { $nuspec.Load($stream) }
        finally { $stream.Dispose() }
        return [pscustomobject]@{ Entries = $archive.Entries.FullName; Metadata = $nuspec.package.metadata }
    } finally { $archive.Dispose() }
}

function New-Repository {
    # Generates a repository from a template and commits it, as versioning needs a commit.
    param([string]$Template, [string]$Name, [string[]]$Options = @(), [ValidateSet('None', 'CI', 'Publish')][string]$Workflows = 'None')

    $path = Join-Path $context.Repositories $Name
    Write-Host "`n== $Template $Name $($Options -join ' ')" -ForegroundColor Cyan
    Invoke-DotNet $context.Root (@('new', $Template, '--name', $Name, '--output', $path, '--sdk-source', $context.Feed, "--debug:custom-hive", $context.Hive) + $Options) | Out-Null
    Assert-That (Test-Path -LiteralPath (Join-Path $path "Src/$Name/packages.lock.json")) "$Name was restored during creation."
    # global.json is strict JSON, so every editor and tool reads it.
    [Text.Json.JsonDocument]::Parse((Get-Content -LiteralPath (Join-Path $path 'global.json') -Raw)).Dispose()
    Assert-Pins $path
    $config = [xml](Get-Content -LiteralPath (Join-Path $path 'nuget.config') -Raw)
    $patterns = $config.SelectNodes("//packageSource[@key='genbox']/package") | ForEach-Object { $_.GetAttribute('pattern') }
    Assert-That (($patterns -join ',') -ceq 'Genbox.Sdk.*') 'Local builds map only the SDK package family.'
    $build = Get-Content -LiteralPath (Join-Path $path 'Build.cs') -Raw
    Assert-That ($build -notmatch '(?m)^#(if|else|elif|endif)\b') 'Build.cs has no unresolved template conditions.'
    # A badge must never lead to a package or a license that the repository does not have.
    $readme = Get-Content -LiteralPath (Join-Path $path 'README.md') -Raw
    $id = $Name -replace '^(?!Genbox\.)', 'Genbox.'
    Assert-That ($readme.Contains("[![NuGet](https://img.shields.io/nuget/v/$id.svg") -eq $build.Contains('Package.')) "$Name has a NuGet badge only when it packs."
    Assert-That ($readme.Contains("[![License](https://img.shields.io/github/license/Genbox/${Name}?style=flat-square)]") -eq (Test-Path -LiteralPath (Join-Path $path 'LICENSE.txt'))) "$Name has a license badge only with a license."
    Assert-That (!$readme.Contains('<!--#')) 'README.md has no unresolved template conditions.'
    foreach ($file in @(Get-Item -LiteralPath (Join-Path $path 'README.md')) + (Get-ChildItem -LiteralPath (Join-Path $path 'Src') -Recurse -Filter '*.csproj')) {
        $text = Get-Content -LiteralPath $file.FullName -Raw
        Assert-That ($text -notmatch '(\r?\n){3}|(\r?\n){2}\z') "$Name/$($file.Name) has no stray blank lines."
        Assert-That ($file.Extension -ne '.csproj' -or $text -cmatch '(?s)\A<Project Sdk="[^"]+">\r?\n.*\n</Project>\s*\z') "$Name/$($file.Name) starts and ends without indentation."
    }
    if ($build.Contains('Package.')) {
        $preset = switch ($Template) {
            'genbox-library' { 'Library' }
            'genbox-generator' { 'SourceGenerator' }
            'genbox-app' { 'Tool' }
        }
        Assert-That ($build.Contains("new Solution(`"$Name.slnx`", Package.$preset(")) "$Name passes the $preset package to its solution."
    } else {
        Assert-That ($build.Contains("new Solution(`"$Name.slnx`")")) "$Name declares a solution without packages."
    }
    $solution = [xml](Get-Content -LiteralPath (Join-Path $path "$Name.slnx") -Raw)
    foreach ($item in $solution.SelectNodes('//*[@Path]')) {
        Assert-That (Test-Path -LiteralPath (Join-Path $path $item.Path) -PathType Leaf) "The generated solution references $($item.Path)."
    }
    Assert-Workflows $path $Workflows $build.Contains('new Test(')
    Invoke-Tool git @('-C', $path, 'init', '--quiet', '--initial-branch', 'main') | Out-Null
    Save-Commit $path 'Initial commit'
    return $path
}

function Edit-BuildScript {
    # Rewrites Build.cs with a regular expression that must match.
    param([string]$Repository, [string]$Pattern, [string]$Replacement)
    $file = Join-Path $Repository 'Build.cs'
    $text = [IO.File]::ReadAllText($file)
    $new = [regex]::Replace($text, $Pattern, $Replacement, 'Multiline')
    Assert-That ($new -cne $text) "Build.cs matches $Pattern."
    [IO.File]::WriteAllText($file, $new, [Text.UTF8Encoding]::new($false))
}

function Add-BuildAction {
    param([string]$Repository, [string]$Action)
    Edit-BuildScript $Repository '^\]\);\r?$' "    $Action,`n]);"
}

function Assert-Pins {
    param([string]$Repository)
    $path = Join-Path $Repository 'global.json'
    $expected = [IO.File]::ReadAllBytes((Join-Path $context.Root 'global.json'))
    Assert-That ([Linq.Enumerable]::SequenceEqual($expected, [IO.File]::ReadAllBytes($path))) 'global.json differs from the SDK checkout. Check the release pins in the root global.json.'
}

function Assert-Assembly {
    param([string]$Repository, [string]$Name, [string]$Configuration = 'Release', [string]$Framework = 'net10.0')
    $assembly = Join-Path $Repository "Src/$Name/bin/$Configuration/$Framework/Genbox.$($Name -replace '^Genbox\.', '').dll"
    Assert-That (Test-Path -LiteralPath $assembly) "$assembly exists."
}

function Set-PackageMetadata {
    param([string]$Repository, [string]$Name)
    $project = Join-Path $Repository "Src/$Name/$Name.csproj"
    $xml = [xml](Get-Content -LiteralPath $project -Raw)
    $xml.Project.PropertyGroup.Description = "Creates greetings with $Name."
    $xml.Project.PropertyGroup.PackageTags = 'greetings;examples'
    $xml.Save($project)
}

function Install-Templates {
    $commit = Invoke-Tool git @('-C', $context.Root, 'rev-parse', 'HEAD')
    Write-Host "== Pack Genbox.Sdk $($context.Version) ($commit)" -ForegroundColor Cyan
    # Lock only the SDK restore. Generated repositories create their own lock files on first restore.
    $packArguments = @('pack', (Join-Path $context.Root 'Genbox.Sdk.slnx'), '--configuration', 'Release', '--artifacts-path', (Join-Path $context.Work 'sdk'), '--output', $context.Feed, '-p:ContinuousIntegrationBuild=true')
    if ($env:GITHUB_ACTIONS -eq 'true' -or $env:CI -in 'true', '1') {
        $packArguments += '-p:RestoreLockedMode=true'
    }
    Invoke-DotNet $context.Root $packArguments | Out-Null
    Assert-That (Test-Path -LiteralPath (Join-Path $context.Work 'sdk/obj/Genbox.Sdk.Builder/project.assets.json')) 'SDK restore uses the temporary artifacts directory.'
    $expected = 'Genbox.Sdk.Library', 'Genbox.Sdk.Console', 'Genbox.Sdk.Web', 'Genbox.Sdk.Test', 'Genbox.Sdk.Benchmark', 'Genbox.Sdk.Example', 'Genbox.Sdk.SourceGenerator', 'Genbox.Sdk.Build', 'Genbox.Sdk.Builder', 'Genbox.Sdk.Templates'
    foreach ($package in $expected) {
        $path = Join-Path $context.Feed "$package.$($context.Version).nupkg"
        Assert-That (Test-Path -LiteralPath $path -PathType Leaf) "$package.$($context.Version).nupkg was packed."
        if ($package -notin 'Genbox.Sdk.Builder', 'Genbox.Sdk.Templates') {
            $sdk = Read-Package $path
            Assert-That ($sdk.Metadata.packageTypes.packageType.name -eq 'MSBuildSdk') "$package is an MSBuild SDK."
            foreach ($file in 'Sdk/Sdk.props', 'Sdk/Sdk.targets') {
                Assert-That ($sdk.Entries -ccontains $file) "$package contains $file."
            }
            Assert-That (!($sdk.Entries -like 'lib/*')) "$package excludes build outputs."
            $configs = @($sdk.Entries -like 'Sdk/*.globalconfig' | Where-Object { $_ -cne 'Sdk/Core/Genbox.Sdk.globalconfig' } | Sort-Object)
            $roleConfigs = switch ($package) {
                'Genbox.Sdk.Library' { "Sdk/$package.globalconfig" }
                'Genbox.Sdk.Test' { "Sdk/$package.globalconfig" }
                'Genbox.Sdk.Benchmark' { "Sdk/$package.globalconfig" }
            }
            Assert-That (($configs -join ',') -ceq ($roleConfigs -join ',')) "$package packs only its own role configuration."
            $build = $package -eq 'Genbox.Sdk.Build'
            Assert-That (($sdk.Entries -ccontains 'Sdk/Version.props') -eq $build) 'Only the Build SDK carries the Builder version.'
            Assert-That (($sdk.Entries -ccontains 'Sdk/Core/Sdk.targets') -ne $build) 'Only role SDKs carry the shared targets.'
        }
        $path
        $symbols = Join-Path $context.Feed "$package.$($context.Version).snupkg"
        if (Test-Path -LiteralPath $symbols -PathType Leaf) { $symbols }
    }
    Assert-That (!(Test-Path -LiteralPath (Join-Path $context.Feed "Genbox.Sdk.$($context.Version).nupkg"))) 'The shared SDK files have no package of their own.'
    Invoke-DotNet $context.Root @('new', 'install', (Join-Path $context.Feed "Genbox.Sdk.Templates.$($context.Version).nupkg"), '--debug:custom-hive', $context.Hive) | Out-Null
}

function Test-TemplateNaming {
    $help = Invoke-DotNet $context.Root @('new', 'genbox-library', '--help', '--debug:custom-hive', $context.Hive)
    Assert-That (!$help.Contains('--sdk-version')) 'The package selects the SDK version.'
    $badge = Join-Path $context.Repositories 'Badge'
    Invoke-DotNet $context.Root @('new', 'genbox-library', '--name', 'Genbox.My-Project', '--output', $badge, '--tests', 'false', '--no-restore', '--debug:custom-hive', $context.Hive) | Out-Null
    Assert-Workflows $badge 'Publish' $false
    Assert-That ((Get-Content -LiteralPath (Join-Path $badge 'README.md') -Raw) -cmatch 'nuget\.org/packages/Genbox\.My-Project/') 'The badge keeps the package name and applies the Genbox prefix once.'
    Assert-That ((Get-Content -LiteralPath (Join-Path $badge 'Src/Genbox.My-Project/Greeting.cs') -Raw) -cmatch 'namespace Genbox\.My_Project;') 'The C# namespace sanitizes the hyphen independently of the package name.'
    Assert-That (!(Test-Path -LiteralPath (Join-Path $badge 'Src/Genbox.My-Project/packages.lock.json')) -and !(Test-Path -LiteralPath (Join-Path $badge 'Src/Genbox.My-Project/obj'))) '--no-restore skips the restore.'
}

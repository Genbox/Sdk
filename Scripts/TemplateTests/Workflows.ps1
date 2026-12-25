# Load the test dependency from the same isolated NuGet cache as the template build.
function Initialize-WorkflowTests {
    $project = Join-Path $context.Work 'WorkflowTests.csproj'
    $version = '18.1.2' # YamlDotNet
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><PackageReference Include="YamlDotNet" Version="[$version]" /></ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $project
    Invoke-DotNet $context.Root @('restore', $project) | Out-Null
    $dll = Join-Path $context.Work "nuget/yamldotnet/$version/lib/netstandard2.0/YamlDotNet.dll"
    # Loading from bytes leaves the temporary cache removable on Windows.
    [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll)) | Out-Null
}

function Read-Yaml([string]$Text) {
    [YamlDotNet.Serialization.DeserializerBuilder]::new().WithDuplicateKeyChecking().Build().Deserialize($Text)
}

function Read-Workflow([string]$File) {
    $text = [IO.File]::ReadAllText($File)
    Assert-That ($text -notmatch '(?m)^\s*#(if|else|elif|endif)\b') "$File has unresolved template conditions."
    Read-Yaml $text
}

function Assert-SharedCall($Call, [string]$Target, [hashtable]$Inputs = @{}) {
    $prefix = "Genbox/.github/.github/$Target@"
    $uses = $Call['uses']
    Assert-That ($uses -cmatch "^$([regex]::Escape($prefix))[a-f0-9]{40}$") "Expected a SHA-pinned call to $Target."
    $actual = $Call['with'] ?? @{}
    Assert-That ($actual.Count -eq $Inputs.Count) "Unexpected inputs to $Target."
    foreach ($key in $Inputs.Keys) {
        Assert-That ($actual[$key] -ceq $Inputs[$key]) "Expected $key=$($Inputs[$key]) on $Target."
    }
}

function Assert-Workflows([string]$Repository, [string]$Mode, [bool]$HasTests) {
    $github = Join-Path $Repository '.github'
    if ($Mode -eq 'None') {
        Assert-That (!(Test-Path -LiteralPath $github)) "$Repository has no workflows."
        return
    }

    $publish = $Mode -eq 'Publish'
    $folder = Join-Path $github 'workflows'
    $files = @(Get-ChildItem -LiteralPath $folder -File)
    Assert-That ($files.Count -eq (1 + [int]$publish)) "Unexpected workflows in $folder."
    Assert-That (!(Test-Path -LiteralPath "$github/actions")) 'The starter has no copies of the shared actions.'
    $ci = Read-Workflow "$folder/ci.yml"
    $inputs = @{}
    if (!$publish) { $inputs['pack'] = 'false' }
    if (!$HasTests) { $inputs['coverage'] = 'false' }
    Assert-SharedCall $ci['jobs']['validate'] 'workflows/shared-validate.yml' $inputs
    Assert-That ($ci['on'].ContainsKey('workflow_call') -eq $publish) 'Only publishing starters expose CI to the release workflow.'
    Assert-That (!$ci.ContainsKey('concurrency') -and $ci['jobs'].Count -eq 1) 'The shared workflow owns concurrency and the runner matrix.'
    $job = @($ci['jobs'].Values)[0]
    Assert-That (!$job.ContainsKey('strategy') -and !$job.ContainsKey('concurrency')) 'The caller must not duplicate the shared matrix or concurrency.'
    $context.Workflows.Add($ci)
    if (!$publish) { return }

    $release = Read-Workflow "$folder/nuget-publish.yml"
    $context.Workflows.Add($release)
    $job = $release['jobs']['publish']
    Assert-That ($release['jobs']['validate']['uses'] -ceq './.github/workflows/ci.yml' -and $job['needs'] -ceq 'validate') 'Publishing requires local CI.'
    Assert-That ($job['environment'] -ceq 'nuget' -and $job['permissions']['id-token'] -ceq 'write') 'NuGet trusted publishing requires the nuget environment and OIDC.'
    Assert-That ($job['steps'].Count -eq 1 -and !$job['steps'][0].ContainsKey('env')) 'The shared publisher handles setup and credentials.'
    Assert-SharedCall $job['steps'][0] 'actions/publish-nuget'
}

# Only read metadata from the pinned revision. Never execute a downloaded workflow.
function Get-SharedContract([string]$Uses, [string[]]$Commands, [Collections.Generic.HashSet[string]]$Problems) {
    if ($Uses -cnotmatch '^Genbox/\.github/\.github/(workflows/[\w-]+\.yml|actions/[\w-]+)@([0-9a-f]{40})$') {
        throw "Expected a full Genbox/.github SHA in $Uses."
    }
    $path = $Matches[1]
    $sha = $Matches[2]
    $action = $path.StartsWith('actions/')
    if ($action) { $path += '/action.yml' }
    $uri = "https://raw.githubusercontent.com/Genbox/.github/$sha/.github/$path"
    $document = Read-Yaml (Invoke-WebRequest -Uri $uri -MaximumRetryCount 5 -RetryIntervalSec 5).Content
    if ($action) { return $document['inputs'] ?? @{} }

    if (!$document['on'].ContainsKey('workflow_call')) { throw "$Uses is not reusable." }
    foreach ($job in $document['jobs'].Values) {
        foreach ($step in $job['steps']) {
            foreach ($match in [regex]::Matches([string]$step['run'], '\bdotnet\s+Build\.cs\s+--\s+([\w-]+)')) {
                $command = $match.Groups[1].Value
                if ($command -notin $Commands) { [void]$Problems.Add("$Uses runs unsupported Builder command '$command'.") }
            }
        }
    }
    $call = $document['on']['workflow_call'] ?? @{}
    return $call['inputs'] ?? @{}
}

function Assert-WorkflowContracts($Documents, [string[]]$Commands) {
    $contracts = @{}
    $problems = [Collections.Generic.HashSet[string]]::new()
    foreach ($document in $Documents) {
        foreach ($job in $document['jobs'].Values) {
            foreach ($call in @($job) + @($job['steps'] ?? @())) {
                $uses = $call['uses']
                if ($uses -notlike 'Genbox/.github/*') { continue }
                if (!$contracts.ContainsKey($uses)) {
                    $contracts[$uses] = Get-SharedContract $uses $Commands $problems
                }
                $inputs = $contracts[$uses]
                $with = $call['with'] ?? @{}
                foreach ($name in $with.Keys) {
                    if (!$inputs.ContainsKey($name)) { [void]$problems.Add("$uses has no input '$name'.") }
                }
                foreach ($name in $inputs.Keys) {
                    $inputDefinition = $inputs[$name]
                    if ($inputDefinition['required'] -eq 'true' -and !$inputDefinition.ContainsKey('default') -and !$with.ContainsKey($name)) {
                        [void]$problems.Add("$uses requires input '$name'.")
                    }
                }
            }
        }
    }
    if ($problems.Count) { throw "Incompatible workflow pins:`n$($problems -join "`n")" }
    Write-Host "Verified $($contracts.Count) pinned workflow and action contracts."
}

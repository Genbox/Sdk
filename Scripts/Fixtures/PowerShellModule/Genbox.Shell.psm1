# Builder publishes the library into lib/.
Add-Type -Path (Join-Path $PSScriptRoot 'lib/Genbox.Shell.dll')

function Get-Greeting {
    param([Parameter(Mandatory)][string]$Name)
    [Genbox.Shell.Greeting]::Create($Name)
}

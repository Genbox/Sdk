# Reports the version of a PowerShell that cannot pack modules. No output means that it can.
# PowerShell 7.4 ships PSResourceGet 1.0, which has no Compress-PSResource. PowerShell 7.5 ships 1.1.
$ErrorActionPreference = 'Stop'
$resourceGet = Get-Module -ListAvailable -Name Microsoft.PowerShell.PSResourceGet | Sort-Object Version -Descending | Select-Object -First 1
if ($PSVersionTable.PSVersion -lt [version]'7.4' -or !$resourceGet -or $resourceGet.Version -lt [version]'1.1.0') {
    Write-Output "PowerShell $($PSVersionTable.PSVersion) with PSResourceGet $(if ($resourceGet) { $resourceGet.Version } else { 'none' })"
}
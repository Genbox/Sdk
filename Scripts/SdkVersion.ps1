# The version of every package, as set in the props that they share.
function Get-SdkVersion([string]$Root) {
    ([xml](Get-Content -LiteralPath (Join-Path $Root 'Src/Sdk.Package.props') -Raw)).Project.PropertyGroup.GenboxSdkVersion
}
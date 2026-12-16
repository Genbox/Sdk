function Write-LocalPins([string]$Source, [string]$Destination, [string]$Version) {
    $json = [Text.Json.Nodes.JsonNode]::Parse([IO.File]::ReadAllText($Source))
    $sdks = $json['msbuild-sdks'].AsObject()
    foreach ($id in @($sdks.Keys)) {
        if ($id.StartsWith('Genbox.Sdk.', [StringComparison]::Ordinal)) { $sdks[$id] = [Text.Json.Nodes.JsonValue]::Create($version) }
    }
    $options = [Text.Json.JsonSerializerOptions]@{ WriteIndented = $true }
    [IO.File]::WriteAllText($Destination, $json.ToJsonString($options).ReplaceLineEndings("`n") + "`n")
}

function Write-LocalConfig([string]$Repository, [string]$Packages, [string]$Destination) {
    $config = Join-Path $Repository 'nuget.config'
    $sources = $null
    if (Test-Path -LiteralPath $config -PathType Leaf) {
        $document = [xml](Get-Content -LiteralPath $config -Raw)
        $sources = $document.SelectSingleNode('/configuration/packageSources')
    }
    if ($sources) {
        $source = $sources.SelectSingleNode("add[@key='genbox']")
        if (!$source) {
            $source = $sources.AppendChild($document.CreateElement('add'))
            $source.SetAttribute('key', 'genbox')
            $mapping = $document.SelectSingleNode('/configuration/packageSourceMapping')
            if ($mapping) {
                $entry = $mapping.AppendChild($document.CreateElement('packageSource'))
                $entry.SetAttribute('key', 'genbox')
                $entry.AppendChild($document.CreateElement('package')).SetAttribute('pattern', 'Genbox.Sdk.*')
            }
        }

        $value = $source.GetAttribute('value')
        if (!$value -or $value -match '^https?://' -or [IO.Path]::GetFullPath($value, $Repository).TrimEnd('\', '/') -cne $Packages.TrimEnd('\', '/')) {
            $source.SetAttribute('value', $Packages)
            $settings = [Xml.XmlWriterSettings]@{ Indent = $true; Encoding = [Text.UTF8Encoding]::new($false) }
            $writer = [Xml.XmlWriter]::Create($config, $settings)
            try { $document.Save($writer) }
            finally { $writer.Dispose() }
        }
    }
    else {
        Write-Host "Using inherited NuGet settings. The Genbox.Sdk.* source should point to $Packages."
    }
}

function Set-LocalRepository([string]$Repository, [string]$Packages, [string]$Pins) {
    $Repository = (Resolve-Path -LiteralPath $Repository).Path
    Write-LocalConfig $Repository $Packages
    Copy-Item -LiteralPath $Pins -Destination (Join-Path $Repository 'global.json') -Force
    Write-Warning "Do not commit local SDK settings in $Repository."
}

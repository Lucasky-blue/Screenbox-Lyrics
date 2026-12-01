<#
.SYNOPSIS
Checks an x64 Release MSIX and the embedded XAML resources against this source tree.
.DESCRIPTION
Does not install or trust the package. Writes PRI dumps and a JSON report to a new
directory. A passing payload check is not a signing, runtime, or licensing approval.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$PackagePath,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [Parameter(Mandatory = $true)][string]$MakePriPath
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$PackagePath = (Resolve-Path -LiteralPath $PackagePath).Path
$MakePriPath = (Resolve-Path -LiteralPath $MakePriPath).Path
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a new output directory to avoid stale validation evidence.' }
$null = New-Item -ItemType Directory -Path $OutputDirectory
$OutputDirectory = (Resolve-Path -LiteralPath $OutputDirectory).Path
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Read-ZipText($Entry) {
    if (!$Entry) { throw 'Required ZIP entry is missing.' }
    $reader = [IO.StreamReader]::new($Entry.Open())
    try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
}

$zip = [IO.Compression.ZipFile]::OpenRead($PackagePath)
try {
    $entries = @{}
    foreach ($entry in $zip.Entries) {
        $name = [Uri]::UnescapeDataString($entry.FullName).Replace('\', '/')
        if ($entries.ContainsKey($name)) { throw "Duplicate package path: $name" }
        $entries[$name] = $entry
    }
    [xml]$manifest = Read-ZipText $entries['AppxManifest.xml']
    [xml]$sourceManifest = Get-Content -LiteralPath (Join-Path $root 'Screenbox\Package.appxmanifest') -Raw
    foreach ($field in @('Name', 'Publisher', 'Version')) {
        if ($manifest.Package.Identity.$field -ne $sourceManifest.Package.Identity.$field) {
            throw "Package $field does not match the source manifest."
        }
    }
    if ($manifest.Package.Identity.ProcessorArchitecture -ne 'x64') { throw 'Only x64 has been validated.' }
    foreach ($name in @('Screenbox.exe', 'resources.pri', 'Screenbox.UI.pri', 'Screenbox.Core.pri',
        'Screenbox.Lively.pri', 'Screenbox.VideoView.pri', 'libvlc.dll', 'libvlccore.dll',
        'plugins/codec/libavcodec_plugin.dll', 'plugins/packetizer/libpacketizer_hevc_plugin.dll',
        'e_sqlite3.dll', 'LICENSE', 'NOTICE.md')) {
        if (!$entries.ContainsKey($name) -or $entries[$name].Length -eq 0) { throw "Missing payload: $name" }
    }
    $forbidden = @($entries.Keys | Where-Object {
        $_ -match '(?i)(\.pdb$|\.(pfx|p12|pem|key)$|Screenbox\.Core\.Tests|first-red-hevc|(^|/)(coreclr\.dll|Screenbox\.dll)$)'
    })
    if ($forbidden.Count) { throw "Unexpected debug/test/credential payload: $($forbidden -join ', ')" }

    $resourcePaths = @{}
    $priCount = 0
    foreach ($name in @($entries.Keys | Where-Object { $_ -match '\.pri$' })) {
        # PRI filenames are flat for this package; do not extract arbitrary ZIP paths.
        if ($name -match '[/\\]' -or $name -in @('.', '..')) { throw "Unexpected nested PRI: $name" }
        $priPath = Join-Path $OutputDirectory $name
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entries[$name], $priPath)
        $dumpPath = "$priPath.xml"
        & $MakePriPath dump /if $priPath /of $dumpPath /o | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "MakePRI failed for $name" }
        $dump = [xml]::new()
        $dump.Load($dumpPath)
        foreach ($resource in $dump.SelectNodes('//NamedResource')) {
            if ($resource.uri -notmatch '/Files/(.+\.xbf)$') { continue }
            $resourcePath = [Uri]::UnescapeDataString($Matches[1]).Replace('\', '/')
            $candidates = @($resource.SelectNodes('Candidate'))
            if (!$candidates.Count) { throw "No candidates for $resourcePath" }
            foreach ($candidate in $candidates) {
                if ($candidate.type -eq 'EmbeddedData') { continue }
                if ($candidate.type -ne 'Path') { throw "Unexpected XBF candidate type: $($candidate.type)" }
                $value = [Uri]::UnescapeDataString([string]$candidate.Value).Replace('\', '/')
                if (!$entries.ContainsKey($value)) { throw "PRI references missing XBF: $value" }
            }
            $resourcePaths[$resourcePath] = $true
        }
        $priCount++
    }

    $checkedXaml = 0
    foreach ($project in @('Screenbox', 'Screenbox.UI', 'Screenbox.Lively', 'Screenbox.VideoView')) {
        $projectRoot = Join-Path $root $project
        foreach ($xaml in Get-ChildItem -LiteralPath $projectRoot -Recurse -File -Filter '*.xaml' |
            Where-Object { $_.FullName -notmatch '\\(bin|obj|AppPackages)\\' }) {
            $relative = $xaml.FullName.Substring($projectRoot.Length + 1).Replace('\', '/')
            $xbf = [IO.Path]::ChangeExtension($relative, '.xbf').Replace('\', '/')
            if ($project -ne 'Screenbox') { $xbf = "$project/$xbf" }
            if (!$resourcePaths.ContainsKey($xbf) -and !$entries.ContainsKey($xbf)) {
                throw "Source XAML has no packaged compiled resource: $xbf"
            }
            $checkedXaml++
        }
    }
    if (!$checkedXaml) { throw 'No source XAML was checked.' }

    $dependencies = @()
    foreach ($dependency in $manifest.Package.Dependencies.PackageDependency) {
        $matched = $false
        foreach ($file in Get-ChildItem -LiteralPath (Split-Path -Parent $PackagePath) -Recurse -File -Filter '*.appx') {
            $dependencyZip = [IO.Compression.ZipFile]::OpenRead($file.FullName)
            try { [xml]$dependencyManifest = Read-ZipText $dependencyZip.GetEntry('AppxManifest.xml') }
            finally { $dependencyZip.Dispose() }
            $identity = $dependencyManifest.Package.Identity
            if ($identity.Name -eq $dependency.Name -and $identity.Publisher -eq $dependency.Publisher -and
                $identity.ProcessorArchitecture -in @('x64', 'neutral') -and
                [version]$identity.Version -ge [version]$dependency.MinVersion) {
                $dependencies += [ordered]@{ Name = $identity.Name; Version = $identity.Version; File = $file.Name }
                $matched = $true
                break
            }
        }
        if (!$matched) { throw "Missing compatible framework package: $($dependency.Name)" }
    }

    $report = [ordered]@{
        Status = 'Payload checks passed; NOT release approval'
        Package = [IO.Path]::GetFileName($PackagePath)
        SHA256 = (Get-FileHash -LiteralPath $PackagePath -Algorithm SHA256).Hash
        Identity = $manifest.Package.Identity.Name
        Publisher = $manifest.Package.Identity.Publisher
        Version = $manifest.Package.Identity.Version
        Architecture = 'x64'
        PackageBytes = (Get-Item -LiteralPath $PackagePath).Length
        PayloadBytes = ($zip.Entries | Measure-Object Length -Sum).Sum
        Entries = $zip.Entries.Count
        PriFilesChecked = $priCount
        SourceXamlChecked = $checkedXaml
        SignaturePresent = $entries.ContainsKey('AppxSignature.p7x')
        Dependencies = $dependencies
        RemainingGates = @('Certificate identity and trusted signature', 'Clean installation and launch',
            'Upgrade and durable-data preservation', 'Corresponding source and complete dependency notices')
    }
    $report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'package-report.json') -Encoding UTF8
    [pscustomobject]$report
}
finally { $zip.Dispose() }
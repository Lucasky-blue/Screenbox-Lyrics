<#
.SYNOPSIS
Exports an unsigned source snapshot, not an installer or a Git history.
.DESCRIPTION
Does not upload, sign, install, modify trust, or delete files. Uses an explicit
directory/extension allowlist and verifies every archived file by SHA-256.
Unknown files in included directories stop export for manual review.
#>
[CmdletBinding()]
param([Parameter(Mandatory = $true)][string]$OutputPath)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Split-Path -Parent $PSScriptRoot)).Path
$OutputPath = [IO.Path]::GetFullPath($OutputPath)
if ([IO.Path]::GetExtension($OutputPath) -ne '.zip') { throw 'OutputPath must end in .zip.' }
if ($OutputPath.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Place the archive outside the source tree.'
}
foreach ($path in @($OutputPath, "$OutputPath.sha256", "$OutputPath.files.json")) {
    if (Test-Path -LiteralPath $path) { throw "Refusing to overwrite: $path" }
}
if (!(Test-Path -LiteralPath (Split-Path -Parent $OutputPath) -PathType Container)) {
    throw 'Create the destination directory first.'
}

$directories = @('.agents', '.config', '.github', 'assets', 'docs', 'scripts',
    'Screenbox', 'Screenbox.Core', 'Screenbox.Core.Tests', 'Screenbox.Lively', 'Screenbox.UI', 'Screenbox.VideoView')
$extensions = @('.cs', '.csproj', '.xaml', '.resw', '.md', '.txt', '.ps1', '.json',
    '.yml', '.yaml', '.props', '.targets', '.config', '.xml', '.pubxml', '.appxmanifest',
    '.slnx', '.dotsettings', '.png', '.jpg', '.jpeg', '.gif', '.svg', '.ico',
    '.ttf', '.otf', '.glif', '.plist', '.fea', '.pe', '.js', '.css', '.html', '.frag')
$rootNames = @('.editorconfig', '.gitattributes', '.gitignore', 'LICENSE')
$fixtures = @('Screenbox.Core.Tests/Assets/VideoCovers/first-red.mp4',
    'Screenbox.Core.Tests/Assets/VideoCovers/first-red-hevc.mp4',
    'Screenbox.Core.Tests/Assets/VideoCovers/embedded.mp4',
    'Screenbox.Core.Tests/Assets/VideoCovers/embedded.mkv')
$files = [Collections.Generic.List[IO.FileInfo]]::new()
$excluded = [Collections.Generic.List[string]]::new()

function Collect-Files([string]$Directory) {
    foreach ($item in Get-ChildItem -LiteralPath $Directory -Force) {
        $relative = $item.FullName.Substring($root.Length + 1).Replace('\', '/')
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Review reparse point before exporting: $relative"
        }
        if ($item.PSIsContainer) {
            if ($item.Name -match '^(bin|obj|\.vs|\.git|AppPackages|BundleArtifacts|TestResults.*|node_modules|artifacts|packages|lyrics-validation|validation-.*|private-media)$') {
                $excluded.Add($relative + '/')
                continue
            }
            if ($Directory -eq $root -and $item.Name -notin $directories) {
                throw "Review unknown root directory: $relative"
            }
            Collect-Files $item.FullName
            continue
        }
        if ($item.Name -match '(?i)(\.(pfx|p12|pem|key|snk|cer|user|suo|log|binlog|db|sqlite|sqlite3|msix|msixbundle|appx|appxbundle|appxsym|pdb|nupkg|zip)$|^\.env($|\.)|\.DotSettings\.user$|^Package\.StoreAssociation\.xml$)') {
            $excluded.Add($relative)
            continue
        }
        if ($item.Extension -in @('.mp4', '.mkv', '.mp3', '.flac', '.m4a', '.wav', '.ogg', '.lrc') -and $relative -notin $fixtures) {
            $excluded.Add($relative)
            continue
        }
        if ($item.Extension -notin $extensions -and $relative -notin $fixtures -and
            !($Directory -eq $root -and $item.Name -in $rootNames)) {
            throw "Review unknown file type: $relative"
        }
        $files.Add($item)
    }
}
Collect-Files $root

$secret = [IO.File]::ReadAllText((Join-Path $root 'Screenbox\Secrets.cs'))
if ($secret -notmatch '\A\s*namespace Screenbox;\s*internal static class Secrets\s*\{\s*public const string SentryDsn = "";\s*\}\s*\z') {
    throw 'Secrets.cs must contain only the empty Sentry DSN template.'
}
foreach ($file in $files | Where-Object Extension -In @('.cs', '.ps1', '.json', '.yml', '.yaml', '.config', '.xml', '.md', '.props', '.csproj')) {
    $text = [IO.File]::ReadAllText($file.FullName)
    if ($text -match '-----BEGIN (RSA |EC |OPENSSH )?PRIVATE KEY-----|ghp_[A-Za-z0-9]{36}|github_pat_[A-Za-z0-9_]{60,}|C:\\Users\\hp\\') {
        throw "Potential private data requires review: $($file.FullName)"
    }
}

$required = @('LICENSE', 'NOTICE.md', 'README.md', 'Screenbox.slnx', 'Directory.Build.props',
    'Directory.Packages.props', 'nuget.config', 'Screenbox/Secrets.cs',
    'Screenbox/Screenbox.csproj', 'docs/SOURCE_SHARING.md', 'scripts/Build-LyricsPreview.ps1') + $fixtures
$relativeNames = @($files | ForEach-Object { $_.FullName.Substring($root.Length + 1).Replace('\', '/') })
foreach ($name in $required) {
    if ($name -notin $relativeNames) { throw "Required source file was excluded: $name" }
}

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$manifest = [Collections.Generic.List[object]]::new()
$zip = [IO.Compression.ZipFile]::Open($OutputPath, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in $files | Sort-Object FullName) {
        $relative = $file.FullName.Substring($root.Length + 1).Replace('\', '/')
        $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName,
            "Screenbox-Lyrics/$relative", [IO.Compression.CompressionLevel]::Optimal)
        $manifest.Add([ordered]@{ Path = $relative; Bytes = $file.Length; SHA256 = $hash })
    }
}
finally { $zip.Dispose() }

$zip = [IO.Compression.ZipFile]::OpenRead($OutputPath)
try {
    if ($zip.Entries.Count -ne $manifest.Count) { throw 'Archive file count mismatch.' }
    foreach ($file in $manifest) {
        $entry = $zip.GetEntry("Screenbox-Lyrics/$($file.Path)")
        if (!$entry -or $entry.Length -ne $file.Bytes) { throw "Archive length mismatch: $($file.Path)" }
        $stream = $entry.Open()
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $hash = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
        finally { $sha.Dispose(); $stream.Dispose() }
        if ($hash -ne $file.SHA256) { throw "Archive hash mismatch: $($file.Path)" }
    }
}
finally { $zip.Dispose() }
$manifest | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath "$OutputPath.files.json" -Encoding UTF8
$hash = (Get-FileHash -LiteralPath $OutputPath -Algorithm SHA256).Hash
"$hash  $([IO.Path]::GetFileName($OutputPath))" | Set-Content -LiteralPath "$OutputPath.sha256" -Encoding ASCII
[pscustomobject]@{
    Archive = $OutputPath
    FilesVerified = $manifest.Count
    ExcludedItems = $excluded.Count
    Bytes = (Get-Item -LiteralPath $OutputPath).Length
    SHA256 = $hash
    Status = 'Source snapshot only; no upload, signature or installation'
}
<#
.SYNOPSIS
Builds the independent Lyrics preview with Visual Studio 2026 MSBuild.
.DESCRIPTION
Builds references and optional local packaging. Does not install, sign, publish,
change system settings or touch the Store app. Unsigned candidates are not releases.
#>
[CmdletBinding()]
param(
    [switch]$Test,
    [switch]$Package,
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [string]$MSBuildPath
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!$MSBuildPath) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (!(Test-Path -LiteralPath $vswhere)) { throw 'Install Visual Studio 2026 with UWP development tools.' }
    $MSBuildPath = & $vswhere -version '[18.0,19.0)' -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
}
if (!$MSBuildPath -or !(Test-Path -LiteralPath $MSBuildPath)) { throw 'Visual Studio 2026 MSBuild was not found.' }
if ((Get-Item -LiteralPath $MSBuildPath).VersionInfo.FileMajorPart -ne 18) { throw 'Use Visual Studio 2026 (v18) MSBuild.' }

[xml]$manifest = Get-Content -LiteralPath (Join-Path $root 'Screenbox\Package.appxmanifest') -Raw
if ($manifest.Package.Identity.Name -ne 'Screenbox.LocalLyrics' -or
    $manifest.Package.Identity.Publisher -ne 'CN=Screenbox Local Lyrics') {
    throw 'Refusing to build: the independent Lyrics package identity is missing.'
}

function Invoke-Build([string]$Project, [string[]]$ExtraArguments) {
    & $MSBuildPath (Join-Path $root $Project) /nologo /m /v:minimal "/p:Configuration=$Configuration" /p:Platform=x64 @ExtraArguments
    if ($LASTEXITCODE -ne 0) { throw "MSBuild failed for $Project (exit $LASTEXITCODE)." }
}

Push-Location $root
try {
    Invoke-Build 'Screenbox\Screenbox.csproj' @('/restore', '/t:Build', '/p:GenerateAppxPackageOnBuild=false')
    if ($Test) {
        Invoke-Build 'Screenbox.Core.Tests\Screenbox.Core.Tests.csproj' @('/restore', '/t:Build')
        [xml]$props = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw
        $framework = @($props.Project.PropertyGroup | ForEach-Object { $_.TargetFramework } | Where-Object { $_ })[0]
        $runner = Join-Path $root "Screenbox.Core.Tests\bin\x64\$Configuration\$framework\Screenbox.Core.Tests.exe"
        if (!(Test-Path -LiteralPath $runner)) { throw "Test runner not found: $runner" }
        & $runner
        if ($LASTEXITCODE -ne 0) { throw "Tests failed (exit $LASTEXITCODE)." }
    }
    if ($Package) {
        Invoke-Build 'Screenbox\Screenbox.csproj' @('/t:Build', '/p:GenerateAppxPackageOnBuild=true', '/p:AppxBundle=Never', '/p:AppxPackageSigningEnabled=false')
        Write-Warning 'Unsigned build artifact only, not a double-click installer. Source sharing does not require signing. See docs/SOURCE_SHARING.md for distribution and validation limits.'
    }
}
finally {
    Pop-Location
}
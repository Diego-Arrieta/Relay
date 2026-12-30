#Requires -Version 5.1
<#
.SYNOPSIS
    Builds the Stream per-user MSI installer for Civil 3D 2025-2027.

.DESCRIPTION
    Compiles Stream (Release) for every supported Civil 3D series, stages the
    Autoloader bundle (Contents\R25.0, Contents\R25.1, Contents\R26.0) and
    builds dist\Stream-Setup-<Version>.msi with WiX Toolset v5 (requires the
    global tool "wix" 5.x and the WixToolset.UI.wixext extension).

.PARAMETER Version
    Installer version. Defaults to <Version> in Stream\Stream.csproj.

.PARAMETER Configuration
    Build configuration (default Release).
#>
[CmdletBinding()]
param(
    [string]$Version,
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'

$installerDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Split-Path -Parent $installerDir
$project = Join-Path $repo 'Stream\Stream.csproj'
$manifest = Join-Path $repo 'Bundle\Stream.bundle\PackageContents.xml'
$licenseRtf = Join-Path $installerDir 'License.rtf'
if (-not (Test-Path $licenseRtf)) { throw "License.rtf not found at $licenseRtf." }
$dist = Join-Path $repo 'dist'
$stage = Join-Path $dist 'stage\Stream.bundle'

# Civil 3D series shipped in the bundle. Stream.csproj maps each series to its AutoCAD.NET package.
$series = @('R25.0', 'R25.1', 'R26.0')

# Resolve version from the project when not supplied.
[xml]$projectXml = Get-Content -Raw -Path $project
$projectVersion = @($projectXml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ }) | Select-Object -First 1
if (-not $Version) { $Version = $projectVersion }

# Keep the manifest and project versions in sync.
[xml]$manifestXml = Get-Content -Raw -Path $manifest
$manifestVersion = $manifestXml.ApplicationPackage.AppVersion
if ($projectVersion -ne $Version) {
    throw "Stream.csproj Version ($projectVersion) does not match the requested installer version ($Version)."
}
if ($manifestVersion -ne $Version) {
    throw "PackageContents.xml AppVersion ($manifestVersion) does not match the installer version ($Version)."
}
$entryVersions = @($manifestXml.ApplicationPackage.Components | ForEach-Object { $_.ComponentEntry.Version } | Select-Object -Unique)
if ($entryVersions.Count -ne 1 -or $entryVersions[0] -ne $Version) {
    throw "PackageContents.xml ComponentEntry Version(s) ($($entryVersions -join ', ')) do not match the installer version ($Version)."
}

if (-not (Get-Command wix -ErrorAction SilentlyContinue)) {
    throw 'wix not found. Install WiX Toolset v5: dotnet tool install --global wix --version 5.0.2'
}

Write-Host "[1/4] Building Stream ($Configuration, v$Version) for $($series -join ', ')..."
foreach ($s in $series) {
    Write-Host "  - $s"
    & dotnet build $project -c $Configuration -p:Version=$Version -p:AcadSeries=$s --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed for series $s." }
}

Write-Host "[2/4] Staging Stream.bundle..."
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Force -Path $stage | Out-Null
Copy-Item -Force $manifest $stage

foreach ($s in $series) {
    $outDir = Join-Path $repo "Stream\bin\$s\$Configuration\net10.0-windows"
    $streamDll = Join-Path $outDir 'Stream.dll'
    if (-not (Test-Path $streamDll)) { throw "Stream.dll not found at $streamDll (series $s)." }

    $contents = Join-Path $stage "Contents\$s"
    New-Item -ItemType Directory -Force -Path $contents | Out-Null
    Copy-Item -Force $streamDll $contents
    Copy-Item -Force (Join-Path $outDir 'Stream.deps.json') $contents
    Get-ChildItem -Path $outDir -Filter '*.dll' | Where-Object { $_.Name -ne 'Stream.dll' } | ForEach-Object {
        Copy-Item -Force $_.FullName $contents
    }
}

Write-Host "[3/4] Building MSI..."
$msi = Join-Path $dist "Stream-Setup-$Version.msi"
if (Test-Path $msi) { Remove-Item -Force $msi }

& wix build (Join-Path $installerDir 'Stream.Installer.wxs') `
    -arch x64 `
    -ext WixToolset.UI.wixext `
    -d "SourceDir=$stage" `
    -d "IconPath=$(Join-Path $installerDir 'Stream.ico')" `
    -d "LicenseRtf=$licenseRtf" `
    -d "Version=$Version" `
    -o $msi
if ($LASTEXITCODE -ne 0) { throw 'wix build failed.' }

Write-Host "[4/4] Done."
Write-Host "MSI: $msi ($([math]::Round((Get-Item $msi).Length / 1KB)) KB)"

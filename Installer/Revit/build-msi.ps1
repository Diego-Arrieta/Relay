#Requires -Version 5.1
<#
.SYNOPSIS
    Builds the Stream for Revit per-user MSI installer and portable ZIP (2025-2027).
#>
[CmdletBinding()]
param(
    [string]$Version,
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'

$installerDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Split-Path -Parent (Split-Path -Parent $installerDir)
$propsFile = Join-Path $repo 'Directory.Build.props'
$project = Join-Path $repo 'src\Stream.Revit\Stream.Revit.csproj'
$addin = Join-Path $installerDir 'Stream.addin'
$licenseRtf = Join-Path $installerDir 'License.rtf'
if (-not (Test-Path $licenseRtf)) { throw "License.rtf not found at $licenseRtf." }
$dist = Join-Path $repo 'dist'
$stage = Join-Path $dist 'stage-revit'

$versions = @(
    @{ Year = '2025'; Tfm = 'net8.0-windows' },
    @{ Year = '2026'; Tfm = 'net8.0-windows' },
    @{ Year = '2027'; Tfm = 'net10.0-windows' }
)

[xml]$propsXml = Get-Content -Raw -Path $propsFile
$projectVersion = @($propsXml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ }) | Select-Object -First 1
if (-not $Version) { $Version = $projectVersion }

if (-not (Get-Command wix -ErrorAction SilentlyContinue)) {
    throw 'wix not found. Install WiX Toolset v5: dotnet tool install --global wix --version 5.0.2'
}

Write-Host "[1/4] Building Stream.Revit ($Configuration, v$Version) for 2025, 2026, 2027..."
foreach ($v in $versions) {
    Write-Host "  - Revit $($v.Year) ($($v.Tfm))"
    & dotnet build $project -c $Configuration -p:Version=$Version -p:RevitVersion=$($v.Year) --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed for Revit $($v.Year)." }
}

Write-Host "[2/4] Staging Revit add-in folders..."
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

foreach ($v in $versions) {
    $outDir = Join-Path $repo "src\Stream.Revit\bin\$($v.Year)\$Configuration\$($v.Tfm)"
    $revitDll = Join-Path $outDir 'Stream.Revit.dll'
    if (-not (Test-Path $revitDll)) { throw "Stream.Revit.dll not found at $revitDll." }

    $yearDir = Join-Path $stage $v.Year
    $streamDir = Join-Path $yearDir 'Stream'
    New-Item -ItemType Directory -Force -Path $streamDir | Out-Null
    Copy-Item -Force $addin $yearDir
    Copy-Item -Force $revitDll $streamDir
    Copy-Item -Force (Join-Path $outDir 'Stream.Revit.deps.json') $streamDir
    Get-ChildItem -Path $outDir -Filter '*.dll' | Where-Object { $_.Name -ne 'Stream.Revit.dll' } | ForEach-Object {
        Copy-Item -Force $_.FullName $streamDir
    }
}

Write-Host "[3/4] Building MSI & portable ZIP..."
$msi = Join-Path $dist "Stream-Revit-Setup-$Version.msi"
if (Test-Path $msi) { Remove-Item -Force $msi }

& wix build (Join-Path $installerDir 'Stream.Revit.Installer.wxs') `
    -arch x64 `
    -ext WixToolset.UI.wixext `
    -d "SourceDir=$stage" `
    -d "IconPath=$(Join-Path $installerDir 'Stream.ico')" `
    -d "LicenseRtf=$licenseRtf" `
    -d "Version=$Version" `
    -o $msi
if ($LASTEXITCODE -ne 0) { throw 'wix build failed.' }

$zip = Join-Path $dist 'Stream-Revit.zip'
if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip

Write-Host "[4/4] Done."
Write-Host "MSI: $msi ($([math]::Round((Get-Item $msi).Length / 1KB)) KB)"
Write-Host "ZIP: $zip ($([math]::Round((Get-Item $zip).Length / 1KB)) KB)"

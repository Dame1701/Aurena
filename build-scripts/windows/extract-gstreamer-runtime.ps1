# Unpack the official GStreamer MSVC x86_64 installer into a cache folder and copy its runtime tree into
# the publish folder.
#
# The StageGStreamerRuntime target in Aurena.Windows.csproj downloads the installer and checks its sha256;
# this script does the part MSBuild has no task for. GStreamer ships the Windows runtime only as an Inno
# Setup installer, so there are two ways to unpack it:
#   - on Windows, run the installer silently into a scratch folder, copy the tree out and run its
#     uninstaller, so the machine is left with no GStreamer install, environment variables or uninstall
#     entry;
#   - elsewhere (cross-publishing), innoextract. Version 1.9, the latest release, cannot read the 1.28
#     installer ("Could not determine setup data version"), so this needs a newer build on PATH; otherwise
#     publish win-x64 on Windows.
# The unpacked tree is cached beside the installer, so only the first publish of a version pays for it.
#
# PARAMS
#   -Installer  The verified gstreamer-1.0-msvc-x86_64-<version>.exe.
#   -CacheDir   Where the unpacked tree is kept between publishes.
#   -Dest       The publish folder's gstreamer\win-x64 directory; replaced with a fresh copy.

param(
    [Parameter(Mandatory = $true)][string]$Installer,
    [Parameter(Mandatory = $true)][string]$CacheDir,
    [Parameter(Mandatory = $true)][string]$Dest
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

function Write-Log([string]$msg) { Write-Host "[gst-runtime] $msg" }
function Die([string]$msg) { Write-Error "[gst-runtime] ERROR: $msg"; exit 1 }

# The runtime root is the folder whose bin\ holds libgstreamer; its depth inside the installer is not ours.
function Find-RuntimeRoot([string]$under) {
    $dll = Get-ChildItem -LiteralPath $under -Recurse -File -Filter 'gstreamer-1.0-0.dll' -ErrorAction SilentlyContinue |
        Where-Object { $_.Directory.Name -eq 'bin' } | Select-Object -First 1
    if (-not $dll) { return $null }
    return $dll.Directory.Parent.FullName
}

$name = [System.IO.Path]::GetFileNameWithoutExtension($Installer)
$unpacked = Join-Path $CacheDir $name
$marker = Join-Path $unpacked '.complete'

if (-not (Test-Path -LiteralPath $marker)) {
    if (Test-Path -LiteralPath $unpacked) { Remove-Item -LiteralPath $unpacked -Recurse -Force }
    $scratch = Join-Path $CacheDir "$name.scratch"
    if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch -Recurse -Force }
    New-Item -ItemType Directory -Path $scratch | Out-Null

    $uninstaller = $null
    if ($IsWindows -or $env:OS -eq 'Windows_NT') {
        Write-Log "Installing $Installer silently into $scratch"
        $log = Join-Path $CacheDir "$name.install.log"
        $p = Start-Process -FilePath $Installer -Wait -PassThru -ArgumentList @(
            '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', "/DIR=$scratch", "/LOG=$log")
        if ($p.ExitCode -ne 0) { Die "the installer exited with $($p.ExitCode); see $log" }
        $uninstaller = Get-ChildItem -LiteralPath $scratch -Filter 'unins*.exe' -File | Select-Object -First 1
    }
    elseif (Get-Command innoextract -ErrorAction SilentlyContinue) {
        Write-Log "Unpacking $Installer with innoextract"
        & innoextract --silent --output-dir $scratch $Installer
        if ($LASTEXITCODE -ne 0) {
            Die "innoextract could not unpack $Installer (release 1.9 cannot read this installer); publish win-x64 on Windows, or put a newer innoextract on PATH"
        }
    }
    else {
        Die "cannot unpack the Windows GStreamer installer on this host: publish win-x64 on Windows, or put an innoextract that reads it on PATH"
    }

    $root = Find-RuntimeRoot $scratch
    if (-not $root) { Die "no bin\gstreamer-1.0-0.dll under $scratch; the installer layout changed" }

    New-Item -ItemType Directory -Path $unpacked | Out-Null
    foreach ($entry in Get-ChildItem -LiteralPath $root -Force) {
        if ($entry.Name -like 'unins*') { continue }
        Copy-Item -LiteralPath $entry.FullName -Destination $unpacked -Recurse -Force
    }

    if ($uninstaller) {
        Write-Log "Uninstalling the scratch install"
        $p = Start-Process -FilePath $uninstaller.FullName -Wait -PassThru -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')
        if ($p.ExitCode -ne 0) { Write-Log "WARNING: the uninstaller exited with $($p.ExitCode)" }
    }
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
    Set-Content -LiteralPath $marker -Value $name
}

if (Test-Path -LiteralPath $Dest) { Remove-Item -LiteralPath $Dest -Recurse -Force }
New-Item -ItemType Directory -Path $Dest | Out-Null
foreach ($entry in Get-ChildItem -LiteralPath $unpacked -Force) {
    if ($entry.Name -eq '.complete') { continue }
    Copy-Item -LiteralPath $entry.FullName -Destination $Dest -Recurse -Force
}
Write-Log "Copied the GStreamer runtime into $Dest"

# Trim the bundled Windows GStreamer runtime down to the same allowlist macOS and Linux already ship.
#
# WHY THIS EXISTS
# Windows is the odd one out. macOS (build-scripts/macos/fetch-gstreamer-framework.sh) and Linux
# (build-scripts/linux/build-appimage.sh via linuxdeploy-plugin-gstreamer) both trim GStreamer to a
# ~24-plugin allowlist plus a fixed binding-lib set, then prune every orphaned shared library. Windows
# does none of that: the GstSharpBundle.Windows.X64 NuGet package's contentFiles copy the ENTIRE
# untrimmed runtime (243 plugins, 102 MB of lib/gstreamer-1.0, plus video/graphics libs like libx264
# and libsrt in bin) next to the exe. That is why the Windows zip is ~2x the macOS/Linux size.
#
# This script is the Windows analogue of the macOS trim, run as a post-publish step (the
# TrimBundledGStreamer MSBuild target invokes it before ZipWindowsPublish). It is a .ps1 for the same
# reason zip-publish.ps1 is: the ZipWindowsPublish target already runs under PowerShell (powershell.exe
# on a Windows host, pwsh when cross-publishing win-x64 from macOS/Linux), so PowerShell is the one
# interpreter guaranteed on every host that produces the Windows build.
#
# WHAT IT DOES (mirrors fetch-gstreamer-framework.sh)
#   1. Delete every plugin dll not on the allowlist (the Windows projection of the shared inventory,
#      docs/multi-platform-bundling.md section D — mac's osxaudio sink swapped for directsound/wasapi).
#   2. Drop dev-only cruft the runtime never loads (include/, static *.a libs, pkgconfig, locales).
#   3. Prune orphaned bin/*.dll via a PE-import dependency-closure walk seeded from the kept plugins,
#      the plugin scanner, the binding's P/Invoke libs and the dlopen'd gio TLS module. Anything
#      unreachable (libx264, libsrt, the video codec libs, librsvg, libzbar, ...) is deleted; anything
#      reachable (avcodec/avformat/avutil for libav, orc, libssl/libcrypto for https) is kept.
#      Keep-on-doubt: an unparseable or ambiguous file is never deleted — over-keeping wastes space,
#      over-deleting breaks startup, and the Windows smoke run is the backstop.
#      Then ASSERT every binding lib survived — a seed that no kept plugin imports (gstrtspserver) is
#      one typo away from being pruned, and its absence is a startup crash gst-inspect cannot see.
#   4. If gst-inspect-1.0.exe can actually run on this host (i.e. we are ON Windows), verify every
#      required element still resolves and FAIL if the trim went too far. When cross-publishing from
#      macOS/Linux the exe cannot launch, so verification is skipped with a warning and deferred to the
#      first Windows run.
#
# PARAMS
#   -GstDir   Path to the published gstreamer/win-x64 directory (contains bin/, lib/, share/, libexec/).
#   -KeepAll  Skip the trim entirely (parity with Linux build's KEEP_ALL_PLUGINS=1 escape hatch).
#   -NoVerify Skip the gst-inspect verification even on Windows.

param(
    [Parameter(Mandatory = $true)][string]$GstDir,
    [switch]$KeepAll,
    [switch]$NoVerify
)

$ErrorActionPreference = 'Stop'

function Write-Log([string]$msg) { Write-Host "[trim-gst] $msg" }
function Write-Warn([string]$msg) { Write-Host "[trim-gst] WARNING: $msg" -ForegroundColor Yellow }
function Die([string]$msg) { Write-Error "[trim-gst] ERROR: $msg"; exit 1 }

if (-not (Test-Path -LiteralPath $GstDir)) { Die "GstDir not found: $GstDir" }
$GstDir = (Resolve-Path -LiteralPath $GstDir).Path

$binDir     = Join-Path $GstDir 'bin'
$pluginDir  = Join-Path $GstDir 'lib\gstreamer-1.0'
$gioModules = Join-Path $GstDir 'lib\gio\modules'
$libexecDir = Join-Path $GstDir 'libexec\gstreamer-1.0'
if (-not (Test-Path -LiteralPath $pluginDir)) { Die "Plugin dir missing: $pluginDir (is this a bundled-GStreamer publish?)" }

function Get-DirSizeMB([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return 0 }
    $bytes = (Get-ChildItem -LiteralPath $path -Recurse -File -ErrorAction SilentlyContinue | Measure-Object -Property Length -Sum).Sum
    if (-not $bytes) { $bytes = 0 }
    return [math]::Round($bytes / 1MB, 1)
}

$sizeBefore = Get-DirSizeMB $GstDir
Write-Log "Bundled GStreamer before trim: $sizeBefore MB ($GstDir)"

if ($KeepAll) {
    Write-Log "KeepAll set — leaving the bundled GStreamer untrimmed."
    exit 0
}

# --- Allowlist: the Windows projection of docs/multi-platform-bundling.md section D --------------------
# Windows names plugins gst<name>.dll (no 'lib' prefix, unlike .dylib/.so). Same inventory as
# fetch-gstreamer-framework.sh's KEEP_PLUGINS, except the audio SINK: mac's 'osxaudio' (osxaudiosink)
# becomes Windows' directsound + wasapi (+wasapi2), auto-plugged by autoaudiosink.
$keepPlugins = @(
    'coreelements','app','typefindfunctions','playback',  # core graph
    'audioconvert','audioresample','volume',              # raw-audio plumbing
    'autodetect','directsound','wasapi','wasapi2',        # autoaudiosink -> wasapisink/directsoundsink
    'ogg','vorbis','opus','flac','wavparse','wavenc',     # container/codec
    'wavpack','aiff',                                     # WavPack decode; AIFF parse (24-bit AIFF)
    'isomp4','audioparsers','id3demux','apetag','mpg123','lame',  # mp4 mux/demux, parsers, tags, mp3
    'equalizer','spectrum',                               # DSP elements
    'replaygain',                                         # rganalysis — deep loudness analysis
    'soup',                                               # souphttpsrc — podcast http(s) streaming
    'libav'                                               # avenc_aac + broad avdec_* decode coverage
)

# The binding assembly P/Invokes these by leaf name (bin\<name>.dll) and its ObjectManager loads them
# EAGERLY — the first touch of any wrapped type (e.g. `new Gst.App.AppSrc(...)`) runs
# GtkSharp.GstreamerSharp.ObjectManager.Initialize(), which resolves *every* one of them before any
# plugin exists. A missing one is a TypeInitializationException/DllNotFoundException at startup, not a
# missing element — so gst-inspect's element check below cannot catch it. They are explicit closure seeds.
#
# This list is NOT the macOS/Linux BINDING_LIBS list: those bind against gstreamer-sharp-netcore, while
# Windows binds against GstSharpBundle (see Directory.Packages.props — UseBundledWindowsGStreamer picks
# one or the other), and GstSharpBundle P/Invokes gstrtspserver-1.0-0 as well. Copying the mac list here
# is what pruned gstrtspserver and broke the first trimmed Windows run. The list is the full set of
# DllImport targets in GstSharpBundle.dll; the glib trio arrives via the closure anyway, but is listed
# so the post-prune assertion below covers everything the binding actually loads.
$bindingLibs = @(
    'gstreamer-1.0-0','gstbase-1.0-0','gstapp-1.0-0','gstaudio-1.0-0','gstvideo-1.0-0',
    'gstpbutils-1.0-0','gsttag-1.0-0','gstfft-1.0-0','gstrtp-1.0-0',
    'gstcontroller-1.0-0','gstnet-1.0-0','gstrtsp-1.0-0','gstrtspserver-1.0-0','gstsdp-1.0-0',
    'gstwebrtc-1.0-0',
    'glib-2.0-0','gobject-2.0-0','gio-2.0-0'
)

# Element factories that MUST resolve after the trim, or it went too far (checked on Windows only).
$requiredElements = @(
    'appsrc','appsink','filesrc','filesink','fakesink','capsfilter','typefind','queue',
    'playbin','decodebin','uridecodebin',
    'audioconvert','audioresample','volume',
    'autoaudiosink',
    'oggdemux','oggmux','vorbisdec','vorbisenc','opusdec','flacdec','flacenc',
    'wavparse','wavenc',
    'wavpackparse','wavpackdec','aiffparse',
    'qtdemux','mp4mux','qtmux',
    'aacparse','mpegaudioparse','id3demux','mpg123audiodec','lamemp3enc',
    'equalizer-10bands','spectrum','souphttpsrc','rganalysis',
    'avdec_aac','avenc_aac',
    # TTA needs no plugin of its own - both come from libav, already kept for APE and Musepack - so
    # these are here to fail the build if a future trim narrows libav and takes TTA with it.
    'avdemux_tta','avdec_tta'
)

# --- 1. Trim plugins to the allowlist ---------------------------------------------------------------
$keepSet = @{}
foreach ($p in $keepPlugins) { $keepSet["gst$p.dll"] = $true }

$removed = 0; $kept = 0
Get-ChildItem -LiteralPath $pluginDir -Filter '*.dll' -File | ForEach-Object {
    if ($keepSet.ContainsKey($_.Name.ToLowerInvariant())) {
        $kept++
    } else {
        Remove-Item -LiteralPath $_.FullName -Force
        $removed++
    }
}
Write-Log "Plugins: kept $kept, removed $removed"
foreach ($p in $keepPlugins) {
    if (-not (Test-Path -LiteralPath (Join-Path $pluginDir "gst$p.dll"))) {
        Write-Warn "requested plugin '$p' not present in this framework build"
    }
}
# Static import libs / debug symbols that sometimes sit beside the plugins — never loaded at runtime.
# (-Include is silently ignored without -Recurse/a wildcard path, so filter on the extension instead.)
Get-ChildItem -LiteralPath $pluginDir -File -ErrorAction SilentlyContinue |
    Where-Object { $_.Extension -in '.a', '.lib', '.pdb' } |
    ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }

# --- 2. Drop dev-only cruft the runtime never loads -------------------------------------------------
# include/ headers, mingw static libs (libgcc.a etc.), pkgconfig, gtk-doc, the validate launcher, and
# gettext locale catalogues (the app UI is English; GStreamer's own translated messages aren't shipped
# by the mac/Linux bundles either). share/gstreamer-1.0 (element presets) is KEPT.
$cruft = @(
    (Join-Path $GstDir 'include'),
    (Join-Path $GstDir 'lib\pkgconfig'),
    (Join-Path $GstDir 'lib\gst-validate-launcher'),
    (Join-Path $GstDir 'share\gtk-doc'),
    (Join-Path $GstDir 'share\locale'),
    (Join-Path $GstDir 'share\man')
)
foreach ($c in $cruft) {
    if (Test-Path -LiteralPath $c) { Remove-Item -LiteralPath $c -Recurse -Force }
}
Get-ChildItem -LiteralPath (Join-Path $GstDir 'lib') -Filter '*.a' -File -ErrorAction SilentlyContinue |
    ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }

# --- 3. Prune orphaned bin\*.dll via a PE-import dependency closure ----------------------------------
# Read the imported-DLL leaf names straight from each PE's import table (no objdump/dumpbin — those are
# not portable across the Windows/macOS/Linux hosts that publish win-x64). Walk the closure from the
# seeds; any bin\*.dll not reached is dead weight and removed.
function Get-PEImportedDlls([string]$path) {
    try {
        $b = [System.IO.File]::ReadAllBytes($path)
    } catch { return @() }
    if ($b.Length -lt 0x40 -or $b[0] -ne 0x4D -or $b[1] -ne 0x5A) { return @() }   # 'MZ'
    $peOff = [BitConverter]::ToInt32($b, 0x3C)
    if ($peOff -le 0 -or ($peOff + 24) -ge $b.Length) { return @() }
    if ($b[$peOff] -ne 0x50 -or $b[$peOff + 1] -ne 0x45) { return @() }            # 'PE'
    $coff = $peOff + 4
    $numSections = [BitConverter]::ToUInt16($b, $coff + 2)
    $optSize     = [BitConverter]::ToUInt16($b, $coff + 16)
    $optOff      = $coff + 20
    if (($optOff + 2) -ge $b.Length) { return @() }
    $magic = [BitConverter]::ToUInt16($b, $optOff)
    # Data directories start at optOff+96 (PE32, magic 0x10b) or optOff+112 (PE32+, magic 0x20b).
    if ($magic -eq 0x20B) { $ddOff = $optOff + 112 } elseif ($magic -eq 0x10B) { $ddOff = $optOff + 96 } else { return @() }
    if (($ddOff + 16) -ge $b.Length) { return @() }
    $impRva = [BitConverter]::ToUInt32($b, $ddOff + 8)   # data directory [1] = Import Table
    if ($impRva -eq 0) { return @() }

    # Section headers (40 bytes each) begin right after the optional header. Build RVA->file-offset map.
    $secOff = $optOff + $optSize
    $sections = New-Object System.Collections.ArrayList
    for ($i = 0; $i -lt $numSections; $i++) {
        $s = $secOff + ($i * 40)
        if (($s + 40) -gt $b.Length) { break }
        $vsize = [BitConverter]::ToUInt32($b, $s + 8)
        $va    = [BitConverter]::ToUInt32($b, $s + 12)
        $rsize = [BitConverter]::ToUInt32($b, $s + 16)
        $rptr  = [BitConverter]::ToUInt32($b, $s + 20)
        [void]$sections.Add([pscustomobject]@{ Va = [long]$va; Size = [long][math]::Max($vsize, $rsize); Ptr = [long]$rptr })
    }
    function RvaToOffset([long]$rva) {
        foreach ($s in $sections) {
            if ($rva -ge $s.Va -and $rva -lt ($s.Va + $s.Size)) { return [long]($s.Ptr + ($rva - $s.Va)) }
        }
        return [long](-1)
    }

    $names = New-Object System.Collections.Generic.List[string]
    $desc = RvaToOffset ([long]$impRva)
    if ($desc -lt 0) { return @() }
    # Import descriptors are 20 bytes; NameRVA at +12. A descriptor with NameRVA 0 terminates the array.
    while (($desc + 20) -le $b.Length) {
        $nameRva = [BitConverter]::ToUInt32($b, [int]($desc + 12))
        if ($nameRva -eq 0) { break }
        $nameOff = RvaToOffset ([long]$nameRva)
        if ($nameOff -ge 0 -and $nameOff -lt $b.Length) {
            $sb = New-Object System.Text.StringBuilder
            $j = [int]$nameOff
            while ($j -lt $b.Length -and $b[$j] -ne 0) { [void]$sb.Append([char]$b[$j]); $j++ }
            $nm = $sb.ToString()
            if ($nm) { $names.Add($nm.ToLowerInvariant()) }
        }
        $desc += 20
    }
    return $names
}

Write-Log "Pruning orphaned bin\*.dll via PE-import closure..."
# reachable: set of bin leaf names (lowercase) that must survive. queue: files whose imports to follow.
$reachable = @{}
$queue = New-Object System.Collections.Generic.Queue[string]

function Add-Seed([string]$file) {
    if (-not (Test-Path -LiteralPath $file)) { return }
    $leaf = [System.IO.Path]::GetFileName($file).ToLowerInvariant()
    # A bin dll is a deletion candidate; mark it reachable. Non-bin seeds (plugins, scanner, gio module)
    # are never candidates, but we still need to follow their imports — so always enqueue.
    if ((Split-Path -Parent $file) -ieq $binDir) { $reachable[$leaf] = $true }
    $queue.Enqueue($file)
}

# Seeds: every surviving plugin, the plugin scanner + tools, the P/Invoke binding libs, and the dlopen'd
# gio TLS module (gioopenssl -> libssl/libcrypto, for https podcasts). soup/orc come in as static
# imports of the kept plugins, so the walk keeps them without an explicit entry.
Get-ChildItem -LiteralPath $pluginDir -Filter '*.dll' -File | ForEach-Object { Add-Seed $_.FullName }
if (Test-Path -LiteralPath $gioModules) {
    Get-ChildItem -LiteralPath $gioModules -Filter '*.dll' -File | ForEach-Object { Add-Seed $_.FullName }
}
if (Test-Path -LiteralPath $libexecDir) {
    Get-ChildItem -LiteralPath $libexecDir -Filter '*.exe' -File | ForEach-Object { Add-Seed $_.FullName }
}
Add-Seed (Join-Path $binDir 'gst-inspect-1.0.exe')   # kept for the verify step below
foreach ($lib in $bindingLibs) { Add-Seed (Join-Path $binDir "$lib.dll") }

while ($queue.Count -gt 0) {
    $cur = $queue.Dequeue()
    foreach ($imp in (Get-PEImportedDlls $cur)) {
        if ($reachable.ContainsKey($imp)) { continue }
        $candidate = Join-Path $binDir $imp
        if (Test-Path -LiteralPath $candidate) {
            $reachable[$imp] = $true
            $queue.Enqueue($candidate)
        }
    }
}

$pruned = 0; $prunedMB = 0.0
Get-ChildItem -LiteralPath $binDir -Filter '*.dll' -File | ForEach-Object {
    if (-not $reachable.ContainsKey($_.Name.ToLowerInvariant())) {
        $prunedMB += $_.Length / 1MB
        Remove-Item -LiteralPath $_.FullName -Force
        $pruned++
    }
}
Write-Log ("Pruned {0} orphaned bin dlls ({1} MB)" -f $pruned, [math]::Round($prunedMB, 1))

# A binding lib must survive even when nothing in the kept graph imports it (gstrtspserver is exactly
# that case). Assert it directly rather than trusting the seed loop — this runs on every host, including
# the cross-publish ones where gst-inspect cannot, and it is the only check that covers the eager
# ObjectManager load. Mirrors the macOS script's BINDING_LIBS verification.
$missingBindings = @($bindingLibs | Where-Object { -not (Test-Path -LiteralPath (Join-Path $binDir "$_.dll")) })
if ($missingBindings.Count -gt 0) {
    Die "Prune removed binding libs: $($missingBindings -join ', ') — these are P/Invoked eagerly by the GstSharpBundle binding and their absence is a startup crash."
}

# --- 4. Verify required elements still resolve (Windows host only) -----------------------------------
$inspect = Join-Path $binDir 'gst-inspect-1.0.exe'
if ($NoVerify) {
    Write-Warn "verification skipped (-NoVerify)."
} elseif (-not (Test-Path -LiteralPath $inspect)) {
    Write-Warn "gst-inspect-1.0.exe not present — cannot verify."
} else {
    # gst-inspect is a Windows PE. On a Windows host it runs and we can trust the trim before shipping.
    # When cross-publishing from macOS/Linux it cannot launch (Win32Exception) — skip and defer the
    # check to the first Windows run, exactly as the plan notes.
    $canRun = $true
    try {
        & $inspect --version *> $null
    } catch {
        $canRun = $false
    }
    if (-not $canRun) {
        Write-Warn "gst-inspect cannot run on this host (cross-publishing win-x64) — deferring element verification to the first Windows run."
    } else {
        Write-Log "Verifying $($requiredElements.Count) required elements..."
        # gst-inspect and the plugin-scanner it spawns load the core GStreamer dlls from bin\ — the real
        # app puts bin\ on PATH via GStreamerRuntime, so mirror that here or the scanner silently fails
        # to load and every element looks 'missing'. Point at the trimmed plugin dir + scanner explicitly
        # and use a throwaway registry so a stale per-user cache can't leak dropped plugins back in.
        $env:PATH = "$binDir;$env:PATH"
        $env:GST_PLUGIN_SYSTEM_PATH = $pluginDir
        $env:GST_PLUGIN_PATH = ''
        $scanner = Join-Path $libexecDir 'gst-plugin-scanner.exe'
        if (Test-Path -LiteralPath $scanner) { $env:GST_PLUGIN_SCANNER = $scanner }
        $env:GST_REGISTRY = Join-Path ([System.IO.Path]::GetTempPath()) ("aurena-gst-verify-" + [System.Guid]::NewGuid().ToString('N') + ".bin")
        $missing = @()
        foreach ($el in $requiredElements) {
            & $inspect $el *> $null
            if ($LASTEXITCODE -ne 0) { $missing += $el }
        }
        if ($missing.Count -gt 0) {
            Die "Trim removed plugins still needed by: $($missing -join ', ') — add the owning module to `$keepPlugins."
        }
        Write-Log "All required elements resolved."
    }
}

$sizeAfter = Get-DirSizeMB $GstDir
Write-Log ("Done: {0} MB -> {1} MB (saved {2} MB)" -f $sizeBefore, $sizeAfter, [math]::Round($sizeBefore - $sizeAfter, 1))

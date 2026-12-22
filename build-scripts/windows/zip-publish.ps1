# Zips a publish directory for distribution. Invoked from Aurena.Windows.csproj's ZipWindowsPublish target.
#
# Lives in a .ps1 file rather than an inline MSBuild <Exec> command because the script uses
# PowerShell variables ($i, $_). When the target runs on macOS/Linux (cross-publishing for
# win-x64), MSBuild's <Exec> shells out through /bin/sh, which would expand those variables to
# empty before pwsh ever saw them. Passing paths as parameters keeps the body shell-proof.
#
# Retry loop: Windows Defender (and other AV) briefly holds newly-written DLLs open after crossgen,
# causing ZipFile to fail with "file in use". Harmless no-op on non-Windows.
param(
    [Parameter(Mandatory = $true)][string]$PublishDir,
    [Parameter(Mandatory = $true)][string]$ZipDest
)

$ErrorActionPreference = 'Stop'

for ($i = 1; $i -le 5; $i++) {
    try {
        if (Test-Path $ZipDest) { Remove-Item -Force $ZipDest }
        try { Add-Type -AssemblyName System.IO.Compression.FileSystem } catch {}
        [System.IO.Compression.ZipFile]::CreateFromDirectory($PublishDir, $ZipDest)
        break
    }
    catch {
        if ($i -ge 5) { Write-Error $_.Exception.Message; exit 1 }
        Start-Sleep -Seconds $i
    }
}

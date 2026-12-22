// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Metadata;

internal interface IFpcalcService
{
    // Null when fpcalc ran but could not fingerprint the file. Throws FpcalcNotInstalledException when there
    // is no fpcalc to run, so "missing tool" and "bad file" are told apart by the answer itself.
    Task<FpcalcResult?> GetFingerprintAsync(string filePath, CancellationToken ct = default);
}

internal class FpcalcService(ILogger<FpcalcService> logger, FingerprintingSettings settings) : IFpcalcService
{
    // An explicit FpcalcPath from appsettings wins; otherwise auto-resolve. A GUI .app launched from
    // Finder doesn't inherit the shell PATH, so a Homebrew-installed fpcalc isn't found by bare name —
    // prefer an absolute path, falling back to PATH for terminal/Linux/Windows launches. See
    // ResolveFpcalcPath and INSTALL.md.
    private readonly string _fpcalcPath =
        string.IsNullOrWhiteSpace(settings.FpcalcPath) ? ResolveFpcalcPath() : settings.FpcalcPath;

    public async Task<FpcalcResult?> GetFingerprintAsync(string filePath, CancellationToken ct = default)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = _fpcalcPath,
            ArgumentList =
            {
                "-json",
                "-length",
                "120",
                filePath
            },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        try
        {
            process.Start();

            // Both pipes are drained together: a process that fills one while the other is being read to the
            // end would otherwise block on its write and never exit.
            var reading = process.StandardOutput.ReadToEndAsync(ct);
            var readingErrors = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            var json = await reading;
            var error = await readingErrors;

            if (process.ExitCode != 0)
            {
                logger.LogWarning(
                    "fpcalc exited with code {Code} for '{File}': {Error}", process.ExitCode, filePath, error);

                return null;
            }

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var fingerprint = root.GetProperty("fingerprint").GetString();
            var duration = root.GetProperty("duration").GetDouble();

            return string.IsNullOrEmpty(fingerprint) ? null : new FpcalcResult(fingerprint, duration);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill();
            }
            catch
            {
                /* best effort */
            }

            throw;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 2)
        {
            logger.LogError(
                "fpcalc not found (tried '{Path}') — install Chromaprint (macOS: 'brew install "
                + "chromaprint'; Debian/Ubuntu: 'sudo apt install libchromaprint-tools')", _fpcalcPath);
            throw new FpcalcNotInstalledException(_fpcalcPath, ex);
        }
        catch (Exception ex) when (ex is not FpcalcNotInstalledException)
        {
            logger.LogError(ex, "Failed to fingerprint '{File}'", filePath);
            return null;
        }
    }

    // A GUI .app launched from Finder gets only a minimal system PATH (no Homebrew bin dir), so the
    // bare name "fpcalc" fails to resolve even when it's installed. Probe known absolute locations
    // first; otherwise return the bare name and let PATH resolve it (a source build with a
    // system-installed Chromaprint).
    private static string ResolveFpcalcPath()
    {
        var exeName = OperatingSystem.IsWindows() ? "fpcalc.exe" : "fpcalc";

        // A copy shipped next to the app wins — and in a release build there always is one: every
        // distributable stages fpcalc here (Aurena.csproj: StageBundledFpcalc). Only source builds
        // fall through to the probes below.
        var bundled = Path.Combine(AppContext.BaseDirectory, exeName);
        if (File.Exists(bundled))
        {
            return bundled;
        }

        if (OperatingSystem.IsMacOS())
        {
            string[] homebrewPaths = ["/opt/homebrew/bin/fpcalc", "/usr/local/bin/fpcalc"];
            foreach (var candidate in homebrewPaths)
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return exeName;
    }
}

internal record FpcalcResult(string Fingerprint, double Duration);
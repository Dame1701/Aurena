// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Metadata;

/// <summary>
/// Runs the fpcalc (Chromaprint) CLI tool to generate an audio fingerprint
/// and duration for a given file.
/// </summary>
public class FpcalcService(ILogger<FpcalcService> logger)
{
    /// <summary>
    /// False if fpcalc was not found on the system. Set on first failed attempt.
    /// </summary>
    public bool IsAvailable { get; private set; } = true;

    /// <summary>
    /// Generates an audio fingerprint for the given file.
    /// Returns null if fpcalc is unavailable, the file cannot be processed,
    /// or the operation is cancelled.
    /// </summary>
    public async Task<FpcalcResult?> GetFingerprintAsync(string filePath, CancellationToken ct = default)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "fpcalc",
                ArgumentList = { "-json", "-length", "120", filePath },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        try
        {
            process.Start();

            var json = await process.StandardOutput.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);

            if (process.ExitCode != 0)
            {
                var error = await process.StandardError.ReadToEndAsync(ct);
                logger.LogWarning("fpcalc exited with code {Code} for '{File}': {Error}",
                    process.ExitCode, filePath, error);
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
            try { process.Kill(); } catch { /* best effort */ }
            throw;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 2)
        {
            IsAvailable = false;
            logger.LogError("fpcalc not found — install Chromaprint (e.g. 'sudo apt install libchromaprint-tools')");
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to fingerprint '{File}'", filePath);
            return null;
        }
    }
}

public record FpcalcResult(string Fingerprint, double Duration);

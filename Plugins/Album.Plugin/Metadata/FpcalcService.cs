// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Metadata;

internal interface IFpcalcService
{
    bool IsAvailable { get; }
    Task<FpcalcResult?> GetFingerprintAsync(string filePath, CancellationToken ct = default);
}

internal class FpcalcService(ILogger<FpcalcService> logger) : IFpcalcService
{
    public bool IsAvailable { get; private set; } = true;

    public async Task<FpcalcResult?> GetFingerprintAsync(string filePath, CancellationToken ct = default)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = "fpcalc",
            ArgumentList = { "-json", "-length", "120", filePath },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        try
        {
            process.Start();

            var json = await process.StandardOutput.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);

            if (process.ExitCode != 0)
            {
                var error = await process.StandardError.ReadToEndAsync(ct);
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

internal record FpcalcResult(string Fingerprint, double Duration);
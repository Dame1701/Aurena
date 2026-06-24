// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Aurena.Core;
using Microsoft.Extensions.Logging;

namespace Aurena.Appliance;

// Reads and sets the KWin output resolution via `kscreen-doctor`. The chosen tier is persisted to
// the data dir and re-applied on startup so it survives reboots regardless of whether KWin's own
// config daemon is running on the minimal kiosk session.
internal sealed class KscreenDisplayService(ILogger<KscreenDisplayService> logger) : IDisplayService
{
    private static readonly IReadOnlyDictionary<ResolutionTier, (int Width, int Height)> TierSizes =
        new Dictionary<ResolutionTier, (int, int)>
        {
            [ResolutionTier.UltraHd4K] = (3840, 2160),
            [ResolutionTier.QuadHd2K] = (2560, 1440),
            [ResolutionTier.FullHd1080] = (1920, 1080),
            [ResolutionTier.Hd720] = (1280, 720)
        };

    private static string PersistPath => Path.Combine(AurenaPaths.DataDirectory, "display-resolution.txt");

    public DisplayResolutionState GetState()
    {
        var output = GetPrimaryOutput();
        if (output?.Modes is null)
        {
            return new DisplayResolutionState(null, new HashSet<ResolutionTier>());
        }

        var supported = new HashSet<ResolutionTier> { ResolutionTier.Native };
        foreach (var (tier, size) in TierSizes)
        {
            if (output.Modes.Any(m => m.Size?.Width == size.Width && m.Size?.Height == size.Height))
            {
                supported.Add(tier);
            }
        }

        return new DisplayResolutionState(ResolveCurrentTier(output), supported);
    }

    public ApplyResult Apply(ResolutionTier tier)
    {
        var output = GetPrimaryOutput();
        if (output?.Name is null)
        {
            return ApplyResult.Failed;
        }

        var modeId = ResolveModeId(output, tier);
        if (modeId is null)
        {
            logger.LogWarning("No mode found for resolution tier {Tier} on output {Output}", tier, output.Name);
            return ApplyResult.Failed;
        }

        // The Pi's vc4-kms-v3d driver rejects any runtime modeset that enlarges the scanout
        // framebuffer, so a higher tier can only be reached by re-establishing from the boot
        // (native) mode. We don't persist here: the caller confirms with the user, then calls
        // PrepareRestart and restarts the session, where ApplyPersisted steps down to this tier.
        if (RequiresSessionRestart(output, tier))
        {
            logger.LogInformation("Resolution tier {Tier} enlarges the framebuffer; session restart required", tier);
            return ApplyResult.RestartRequired;
        }

        Persist(tier);
        RunSet($"output.{output.Name}.mode.{modeId}");
        return ApplyResult.AppliedLive;
    }

    public void PrepareRestart(ResolutionTier tier)
    {
        Persist(tier);
    }

    public void ApplyPersisted()
    {
        try
        {
            if (!File.Exists(PersistPath))
            {
                return;
            }

            if (Enum.TryParse<ResolutionTier>(File.ReadAllText(PersistPath).Trim(), out var tier))
            {
                Apply(tier);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to apply persisted resolution");
        }
    }

    private static ResolutionTier? ResolveCurrentTier(KscreenOutput output)
    {
        if (output.CurrentModeId is null)
        {
            return null;
        }

        if (output.PreferredModes?.Contains(output.CurrentModeId) == true)
        {
            return ResolutionTier.Native;
        }

        var current = output.Modes?.FirstOrDefault(m => m.Id == output.CurrentModeId);
        if (current?.Size is null)
        {
            return null;
        }

        foreach (var (tier, size) in TierSizes)
        {
            if (current.Size.Width == size.Width && current.Size.Height == size.Height)
            {
                return tier;
            }
        }

        return null;
    }

    private static string? ResolveModeId(KscreenOutput output, ResolutionTier tier)
    {
        if (tier == ResolutionTier.Native)
        {
            return output.PreferredModes?.FirstOrDefault() ?? output.Modes?.FirstOrDefault()?.Id;
        }

        if (!TierSizes.TryGetValue(tier, out var size))
        {
            return null;
        }

        return output.Modes?
            .Where(m => m.Size?.Width == size.Width && m.Size?.Height == size.Height)
            .OrderByDescending(m => m.RefreshRate)
            .FirstOrDefault()?.Id;
    }

    private static bool RequiresSessionRestart(KscreenOutput output, ResolutionTier tier)
    {
        var target = TargetSize(output, tier);
        var current = CurrentSize(output);
        if (target is null || current is null)
        {
            return false;
        }

        return target.Value.Width > current.Value.Width || target.Value.Height > current.Value.Height;
    }

    private static (int Width, int Height)? TargetSize(KscreenOutput output, ResolutionTier tier)
    {
        if (tier == ResolutionTier.Native)
        {
            var preferredId = output.PreferredModes?.FirstOrDefault();
            var preferred = output.Modes?.FirstOrDefault(m => m.Id == preferredId) ?? output.Modes?.FirstOrDefault();
            return preferred?.Size is { } size ? (size.Width, size.Height) : null;
        }

        return TierSizes.TryGetValue(tier, out var tierSize) ? tierSize : null;
    }

    private static (int Width, int Height)? CurrentSize(KscreenOutput output)
    {
        var current = output.Modes?.FirstOrDefault(m => m.Id == output.CurrentModeId);
        return current?.Size is { } size ? (size.Width, size.Height) : null;
    }

    private KscreenOutput? GetPrimaryOutput()
    {
        var json = RunCapture("-j");
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        KscreenReport? report;
        try
        {
            report = JsonSerializer.Deserialize(json, KscreenJsonContext.Default.KscreenReport);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to parse kscreen-doctor output");
            return null;
        }

        return report?.Outputs?
            .Where(o => o is { Connected: true, Enabled: true })
            .OrderBy(o => o.Priority)
            .FirstOrDefault();
    }

    private string? RunCapture(string arguments)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo("kscreen-doctor", arguments)
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false
                }
            };
            process.Start();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(5000);
            return output;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "kscreen-doctor {Args} failed", arguments);
            return null;
        }
    }

    private void RunSet(string arguments)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo("kscreen-doctor", arguments)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false
                }
            };
            process.Start();
            var stdout = process.StandardOutput.ReadToEnd().Trim();
            var stderr = process.StandardError.ReadToEnd().Trim();
            process.WaitForExit(5000);

            logger.LogInformation(
                "kscreen-doctor {Args} → exit {Code}{Out}{Err}",
                arguments,
                process.ExitCode,
                stdout.Length > 0 ? " | out: " + stdout : string.Empty,
                stderr.Length > 0 ? " | err: " + stderr : string.Empty);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "kscreen-doctor {Args} failed", arguments);
        }
    }

    private void Persist(ResolutionTier tier)
    {
        try
        {
            File.WriteAllText(PersistPath, tier.ToString());
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to persist resolution choice");
        }
    }
}
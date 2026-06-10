// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Services;
using GLib;
using Microsoft.Extensions.Logging;
using Application = Gst.Application;
using Thread = System.Threading.Thread;

namespace Audora.Audio;

public sealed class GStreamerRuntime : IAudioRuntime, IDisposable
{
    private MainLoop? _glibLoop;

    public GStreamerRuntime(ILogger<GStreamerRuntime> logger)
    {
        PrependBundledRuntimeToPath(logger);
        LogPreflightDiagnostics(logger);

        logger.LogDebug("GStreamer: calling Application.Init()");
        Application.Init();
        logger.LogDebug("GStreamer: Application.Init() complete");

        _glibLoop = new MainLoop();
        new Thread(() => _glibLoop!.Run())
        {
            IsBackground = true,
            Name = "GStreamer GLib Loop"
        }.Start();
    }

    public void Dispose()
    {
        _glibLoop?.Quit();
        _glibLoop = null;
    }

    private static void PrependBundledRuntimeToPath(ILogger logger)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var bundledBin = Path.Combine(AppContext.BaseDirectory, "gstreamer", "win-x64", "bin");
        if (!Directory.Exists(bundledBin))
        {
            return;
        }

        var current = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var alreadyPresent = current
            .Split(Path.PathSeparator)
            .Any(entry => string.Equals(entry, bundledBin, StringComparison.OrdinalIgnoreCase));

        if (alreadyPresent)
        {
            return;
        }

        Environment.SetEnvironmentVariable("PATH", bundledBin + Path.PathSeparator + current);
        logger.LogDebug("GStreamer: using bundled runtime at {Path}", bundledBin);
    }

    private static void LogPreflightDiagnostics(ILogger logger)
    {
        logger.LogDebug("GStreamer: preflight — OS: {OS}, 64-bit process: {Is64}",
            Environment.OSVersion, Environment.Is64BitProcess);

        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var envVars = new[]
        {
            "GSTREAMER_1_0_ROOT_MSVC_X86_64",
            "GSTREAMER_1_0_ROOT_MSVC_X86",
            "GSTREAMER_1_0_ROOT_X86_64",
            "GST_PLUGIN_PATH",
            "GST_PLUGIN_SYSTEM_PATH",
            "GST_REGISTRY_1_0"
        };

        var anyFound = false;
        foreach (var name in envVars)
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (value is not null)
            {
                logger.LogDebug("GStreamer: {Var} = {Value}", name, value);
                anyFound = true;
            }
        }

        if (!anyFound)
        {
            logger.LogWarning(
                "GStreamer: none of the expected GStreamer environment variables are set.");
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var gstPathEntries = path
            .Split(Path.PathSeparator)
            .Where(p => p.Contains("gstreamer", StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var entry in gstPathEntries)
        {
            logger.LogDebug("GStreamer: PATH entry: {Entry}", entry);
        }

        if (gstPathEntries.Count == 0)
        {
            logger.LogWarning("GStreamer: no GStreamer entries found in PATH");
        }
    }
}
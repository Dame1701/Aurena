// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using Aurena.Audio.GStreamer.Native;
using Aurena.Core.Services;
using GLib;
using Microsoft.Extensions.Logging;
using Application = Gst.Application;
using Thread = System.Threading.Thread;

namespace Aurena.Audio.GStreamer;

public sealed class GStreamerRuntime : IAudioRuntime, IDisposable
{

    // Set before Dispose asks the loop to Quit, so the loop thread can tell an expected shutdown from an
    // unexpected exit (the latter is the "VU bars vanish until restart" failure and must be surfaced).
    private volatile bool _disposing;
    private GstMainLoop? _glibLoop;

    public GStreamerRuntime(ILogger<GStreamerRuntime> logger)
    {
        PrependBundledRuntimeToPath(logger);
        DisableRegistryForkOnWindows(logger);
        ConfigureProxyResolver(logger);
        LogPreflightDiagnostics(logger);

        logger.LogDebug("GStreamer: calling Application.Init()");
        Application.Init();
        logger.LogDebug("GStreamer: Application.Init() complete");

        // The native binding shares the library the old one just initialised; this proves it resolved.
        var version = GstNative.Init();
        if (version < GstNative.MinimumSupported)
        {
            logger.LogWarning("GStreamer: version {Version} is older than the oldest supported, {Minimum}",
                version, GstNative.MinimumSupported);
        }
        else
        {
            logger.LogDebug("GStreamer: version {Version}", version);
        }

        // Before anything builds a pipeline: libmpg123 cannot safely have two decoders constructed at
        // once, and it is what decodebin picks for mp3 by default. See Mp3DecoderHardening.
        Mp3DecoderHardening.Apply(logger, Mp3DecoderHardening.FeatureRankOverride());

        // Backstop for a managed exception thrown out of a native GLib callback (e.g. a Bus.Message
        // signal handler). Without a handler here GtkSharp's default unwinds through the native frame
        // and can tear down MainLoop.Run() on the loop thread — killing ALL bus dispatch (spectrum/VU
        // levels, pipeline error/warning messages) for the rest of the session while GStreamer's own
        // streaming threads keep audio flowing, with no trace in the log. Log it and keep the loop
        // alive; the per-callback try/catch guards are the first line, this is the safety net.
        ExceptionManager.UnhandledException += args =>
        {
            logger.LogError(args.ExceptionObject as Exception,
                "GStreamer: unhandled managed exception in a native GLib callback — keeping the GLib loop alive");
            args.ExitApplication = false;
        };

        var loop = _glibLoop = new GstMainLoop();
        new Thread(() =>
        {
            loop.Run();

            // Run() only returns when the loop stops. We stop it deliberately in Dispose (app shutdown); any
            // other return means the shared loop has died mid-session — from here on NO bus message is
            // dispatched (spectrum/VU levels, pipeline error/warning), while GStreamer's own streaming threads
            // keep audio flowing. That is exactly the "VU bars vanish and only a restart brings them back"
            // report, and it was previously silent. Surface it loudly so the cause is provable next time.
            if (!_disposing)
            {
                logger.LogError(
                    "GStreamer: the shared GLib main loop exited unexpectedly — all bus dispatch (spectrum/VU "
                    + "levels, pipeline errors) is now dead for the rest of this session; a restart is required");
            }
        })
        {
            IsBackground = true,
            Name = "GStreamer GLib Loop"
        }.Start();
    }

    public void Dispose()
    {
        _disposing = true;
        _glibLoop?.Quit();
        _glibLoop = null;
    }

    // GLib reads environment via g_getenv, which does NOT see values set by .NET's
    // Environment.SetEnvironmentVariable on Linux — so the var must be set through GLib's own
    // g_setenv to be visible to GIO/GStreamer.
    [DllImport("libglib-2.0.so.0")]
    private static extern int g_setenv(
        [MarshalAs(UnmanagedType.LPWStr)] string variable,
        [MarshalAs(UnmanagedType.LPWStr)] string value,
        int overwrite);

    // When streaming over http(s) (e.g. podcasts), souphttpsrc asks GIO for the default proxy
    // resolver. On Linux that resolver probes the desktop proxy portal via libproxy, and on some
    // systems that call is denied/unavailable ("pxbackend ... NotAllowed: not available inside the
    // sandbox") and then crashes the whole process. Forcing GIO's dummy (direct-connection) resolver
    // sidesteps that path entirely. Only applied when the user has NOT configured a proxy — an
    // explicit proxy env var, or a pre-set GIO_USE_PROXY_RESOLVER, is left untouched.
    private static void ConfigureProxyResolver(ILogger logger)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GIO_USE_PROXY_RESOLVER")))
        {
            return;
        }

        string[] proxyVars = ["http_proxy", "https_proxy", "HTTP_PROXY", "HTTPS_PROXY", "all_proxy", "ALL_PROXY"];
        if (proxyVars.Any(v => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(v))))
        {
            return;
        }

        try
        {
            // Set via GLib (overwrite=1) so g_getenv/GIO actually see it; .NET's SetEnvironmentVariable
            // does not propagate to glibc on Linux.
            g_setenv("GIO_USE_PROXY_RESOLVER", "dummy", 1);
            logger.LogDebug(
                "GStreamer: set GIO_USE_PROXY_RESOLVER=dummy via g_setenv to bypass the proxy portal resolver");
        }
        catch (DllNotFoundException ex)
        {
            logger.LogWarning(ex, "GStreamer: could not load libglib to set GIO_USE_PROXY_RESOLVER");
        }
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

    // Every fresh unzip resets every plugin file's mtime, so the cached registry looks stale on every
    // launch and GStreamer forks gst-plugin-scanner.exe to rescan it (a crash-sandbox for the scan, not
    // needed here since the trimmed plugin set is already gst-inspect-verified at build time). That
    // scanner is a console-subsystem exe launched from this windowed app, so Windows pops a console
    // window for it on every startup. GST_REGISTRY_FORK=no makes GStreamer scan in-process instead of
    // forking, which removes the window entirely. Plain Environment.SetEnvironmentVariable (not g_setenv)
    // is enough here — unlike Linux's glibc, Windows' CRT getenv shares the same process environment
    // block that Win32's SetEnvironmentVariableW updates, which is already relied on above for PATH.
    private static void DisableRegistryForkOnWindows(ILogger logger)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Environment.SetEnvironmentVariable("GST_REGISTRY_FORK", "no");
        logger.LogDebug("GStreamer: set GST_REGISTRY_FORK=no to scan the plugin registry in-process (avoids a flashing gst-plugin-scanner.exe console window)");
    }

    private static void LogPreflightDiagnostics(ILogger logger)
    {
        logger.LogDebug("GStreamer: preflight — OS: {OS}, 64-bit process: {Is64}",
            Environment.OSVersion, Environment.Is64BitProcess);

        if (OperatingSystem.IsMacOS())
        {
            // gstreamer-sharp loads its dylibs by leaf name, so dyld must already have the GStreamer
            // libdir (a bundled framework, or Homebrew) on DYLD_FALLBACK_LIBRARY_PATH (captured at
            // process start). When this logs empty, the value set by the re-exec / run config / launchctl
            // did not reach this process (macOS can strip DYLD_* when a process is launched under a
            // debugger) and Application.Init() is about to fail.
            var fallback = Environment.GetEnvironmentVariable("DYLD_FALLBACK_LIBRARY_PATH");
            if (string.IsNullOrEmpty(fallback))
            {
                logger.LogWarning(
                    "GStreamer: DYLD_FALLBACK_LIBRARY_PATH is not set in this process — GStreamer's dylibs "
                    + "will not be found and Application.Init() will fail. Launch via the run config that "
                    + "sets it (or `dotnet run`, which re-execs with it)");
            }
            else
            {
                logger.LogDebug("GStreamer: DYLD_FALLBACK_LIBRARY_PATH = {Value}", fallback);
            }

            return;
        }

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
                "GStreamer: none of the expected GStreamer environment variables are set");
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
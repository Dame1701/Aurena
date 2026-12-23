// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Aurena;

/// <summary>
///     Puts GStreamer's dylibs on the loader's search path for a macOS launch, by re-executing the process once
///     with the right environment. Runs from <c>PlatformIntegration.BeforeStart</c>, ahead of everything else.
/// </summary>
internal static class MacGStreamerBootstrap
{
    // GStreamer's dylibs, and the plugins and the scanner it loads, find each other by leaf name, so dyld
    // only finds them if their directory is on DYLD_FALLBACK_LIBRARY_PATH (and Aurena's binding tries the
    // loader's search first, so every library comes from one copy; see GstLibraries). That
    // variable is captured by dyld at process start, so setting it from managed code is too late, and an
    // IDE or macOS can strip DYLD_* from the launched environment. So resolve where GStreamer lives,
    // and when its dir is not already on the path, set the relevant vars on the real (libc) environment
    // and re-exec this process once — guarded by a marker var to avoid looping.
    //
    // Two sources, preferred in order: a GStreamer.framework bundled inside the .app (a self-contained
    // release — needs the plugin/scanner/registry vars too, see ResolveBundledGStreamerEnv), else the
    // system (Homebrew) install used by dev builds and the same-as-Linux unbundled path.
    // Skipped under a debugger so the exec never detaches the session (the run config supplies the variables
    // for that path instead).
    internal static void Ensure(string[] args)
    {
        if (Debugger.IsAttached)
        {
            return;
        }

        const string marker = "AURENA_GSTREAMER_DYLD_REEXEC";
        if (Environment.GetEnvironmentVariable(marker) is not null)
        {
            return;
        }

        var exe = Environment.ProcessPath;
        if (exe is null)
        {
            return;
        }

        if ((ResolveBundledGStreamerEnv(exe) ?? ResolveHomebrewGStreamerEnv()) is not { } env)
        {
            return;
        }

        var fallback = Environment.GetEnvironmentVariable("DYLD_FALLBACK_LIBRARY_PATH");
        if (fallback is not null && Array.IndexOf(fallback.Split(':'), env.LibDir) >= 0)
        {
            return;
        }

        // setenv updates the real libc environment (Environment.SetEnvironmentVariable only touches a
        // managed cache), so the re-exec'd image inherits the new search path. DYLD first (leaf-name
        // resolution), then any source-specific vars (the bundled framework also needs its plugin dir,
        // scanner and a writable registry — none apply to a system install).
        setenv("DYLD_FALLBACK_LIBRARY_PATH", string.IsNullOrEmpty(fallback) ? env.LibDir : $"{env.LibDir}:{fallback}", 1);
        foreach (var (name, value) in env.Extra)
        {
            setenv(name, value, 1);
        }

        setenv(marker, "1", 1);

        // Build a null-terminated argv (program path first) and pin it for the execv call.
        string[] argv = [exe, .. args];
        var argvPtrs = new IntPtr[argv.Length + 1];
        for (var i = 0; i < argv.Length; i++)
        {
            argvPtrs[i] = Marshal.StringToCoTaskMemUTF8(argv[i]);
        }

        var pinned = GCHandle.Alloc(argvPtrs, GCHandleType.Pinned);
        Console.Out.Flush();
        Console.Error.Flush();

        // Replaces the process image (same PID); only returns if it fails, in which case startup
        // continues and surfaces a clear GStreamer load error rather than aborting here.
        execv(exe, pinned.AddrOfPinnedObject());
    }

    // A GStreamer.framework bundled inside the .app makes the release self-contained (no brew/apt step).
    // The apphost runs at Aurena.app/Contents/MacOS/Aurena, so the framework sits one level up under
    // Contents/Frameworks. Unlike a system install — which has well-known default plugin paths and a
    // scanner on PATH — a relocated framework must be pointed at its own bits explicitly:
    //   GST_PLUGIN_SYSTEM_PATH  the bundled plugin dir (the host's default path won't find it)
    //   GST_PLUGIN_SCANNER      the bundled scanner binary (used to introspect plugins out-of-process)
    //   GST_REGISTRY            a writable cache path — the signed .app is read-only, so the plugin
    //                           registry cannot live inside the bundle
    // Returns null when no framework is bundled (dev builds, the unbundled same-as-Linux path), so the
    // caller falls back to the system install.
    private static GStreamerEnv? ResolveBundledGStreamerEnv(string exePath)
    {
        var macOsDir = Path.GetDirectoryName(exePath);
        if (macOsDir is null)
        {
            return null;
        }

        var versionDir = Path.Combine(macOsDir, "..", "Frameworks", "GStreamer.framework", "Versions", "1.0");
        var libDir = Path.GetFullPath(Path.Combine(versionDir, "lib"));
        if (!Directory.Exists(libDir))
        {
            return null;
        }

        var pluginDir = Path.Combine(libDir, "gstreamer-1.0");
        var scanner = Path.GetFullPath(Path.Combine(versionDir, "libexec", "gstreamer-1.0", "gst-plugin-scanner"));
        var registry = Path.Combine(Path.GetTempPath(), "aurena-gstreamer-registry.bin");

        return new GStreamerEnv(libDir, [
            ("GST_PLUGIN_SYSTEM_PATH", pluginDir),
            ("GST_PLUGIN_SCANNER", scanner),
            ("GST_REGISTRY", registry)
        ]);
    }

    // The system (Homebrew) install — Apple Silicon: /opt/homebrew/lib, Intel: /usr/local/lib. Used by
    // dev builds and the unbundled release that depends on a host GStreamer (the same model as Linux).
    // Homebrew's default plugin path and scanner are already correct, so only DYLD needs setting.
    private static GStreamerEnv? ResolveHomebrewGStreamerEnv()
    {
        var libDir = Array.Find(["/opt/homebrew/lib", "/usr/local/lib"], Directory.Exists);
        return libDir is null ? null : new GStreamerEnv(libDir, []);
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int execv(string path, IntPtr argv);

    [DllImport("libc", SetLastError = true)]
    private static extern int setenv(string name, string value, int overwrite);

    // The directory holding GStreamer's dylibs (goes on DYLD_FALLBACK_LIBRARY_PATH) plus any extra env
    // vars a given source needs. Extra is empty for a system install; the bundled framework adds plugin
    // path / scanner / registry (see ResolveBundledGStreamerEnv).
    private readonly record struct GStreamerEnv(string LibDir, IReadOnlyList<(string Name, string Value)> Extra);
}

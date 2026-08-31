// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Aurena.Core;
using Avalonia;
using ReactiveUI.Avalonia;
using Serilog;

namespace Aurena;

internal sealed class Program
{
    // Held for the whole process lifetime to enforce single-instance — see TryAcquireSingleInstanceLock.
    // Kept in a static field so the GC does not finalize the mutex (releasing it) while the app runs.
    private static Mutex? singleInstanceMutex;

    [STAThread]
    public static void Main(string[] args)
    {
        // --help must short-circuit before any startup side effect (log dir, GStreamer re-exec,
        // single-instance mutex) so it stays a pure query that never touches the machine.
        if (args.Any(arg => arg is "--help" or "-h" or "/?"))
        {
            PrintHelp();
            return;
        }

        EnsureBundledGStreamer(args);

        // Avalonia's Linux platform integration (Tmds.DBus) disposes its D-Bus
        // connection during shutdown and attempts to notify observers via the
        // Avalonia sync context. By that point the dispatcher is already cancelled,
        // causing a TaskCanceledException on a background thread. Since there is no
        // way to control the ordering of Avalonia's own internal shutdown, suppress
        // this specific exception class here — legitimate TaskCanceledExceptions
        // are always observed at the await site and never reach this handler.
        // Route Avalonia's own diagnostics (LogToTrace) to stderr so they land in the kiosk
        // session log — otherwise the Trace sink goes nowhere on a headless Linux process and
        // renderer/GL-fallback messages are invisible.
        Trace.Listeners.Add(new TextWriterTraceListener(Console.Error));

        var culture = new CultureInfo("en-GB");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;

        // Bootstrap logger: gives the very early startup path (and the handler below) a real sink before
        // the configured logger exists — that one is built from appsettings.json, so a settings load
        // failure would otherwise vanish. App startup swaps in the configured logger and deletes this
        // file once it is up, so bootstrap.log only survives when something failed this early.
        Directory.CreateDirectory(AurenaPaths.LogDirectory);
        Log.Logger = new LoggerConfiguration()
            .WriteTo.File(AurenaPaths.BootstrapLogFilePath)
            .CreateLogger();

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is TaskCanceledException ||
                e.ExceptionObject is AggregateException { InnerException: TaskCanceledException })
            {
                Environment.Exit(0);
                return;
            }

            // Log fatal exceptions. With the bootstrap logger above (or the configured logger once
            // startup wires it up) the exception lands in a file rather than vanishing.
            if (e.ExceptionObject is Exception ex)
            {
                Log.Fatal(ex, "Unhandled exception — terminating: {IsTerminating}", e.IsTerminating);
                Log.CloseAndFlush();
            }
        };

        // A Task that faults with nobody awaiting it is, by default, swallowed silently at finalization —
        // a background pump or fire-and-forget can wedge or corrupt state with no trace. Observe it, log it,
        // and mark it observed so it stays a logged warning rather than escalating. This is the safety net;
        // the fix for any given fault is still to await/catch it at its owner (see the loudness PCM pump).
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error(e.Exception, "Unobserved task exception — observed and suppressed");
            e.SetObserved();
        };

        // A relaunch after a staged restore passes --restarted: wait for the outgoing instance to release the
        // single-instance mutex rather than bowing out, so the handoff completes instead of being seen as a duplicate.
        var isRestartHandoff = args.Any(arg => string.Equals(arg, "--restarted", StringComparison.OrdinalIgnoreCase));
        if (!TryAcquireSingleInstanceLock(isRestartHandoff))
        {
            Log.Information("Another instance of Aurena is already running — exiting.");
            Log.CloseAndFlush();
            Console.Error.WriteLine("[Aurena] Another instance is already running — exiting.");
            Environment.Exit(0);
            return;
        }

        BuildAvaloniaApp()
            .StartWithClassicDesktopLifetime(args);
    }

    // Startup options — kept in sync with the flag/env-var checks in App.axaml.cs and the GL backend
    // override in ResolveRenderingMode. Written to stdout (not the logger) so `--help` is a plain query
    // that a shell or script can capture.
    private static void PrintHelp()
    {
        Console.WriteLine(
            """
            Aurena — a media appliance.

            Usage: Aurena [options]

            Options:
              --kiosk           Run as a fullscreen kiosk appliance.
              --testmode        Swap real appliance services (e.g. Wi-Fi) for in-memory fakes,
                                so the kiosk controls can be exercised without the hardware.
              --screenrecord    Open the main window at a fixed centred 1920x1080, ignoring any
                                persisted geometry — a predictable frame to capture.
              --renderdiag      Draw Avalonia's renderer overlays on the main window (FPS, dirty
                                rects, layout- and render-time graphs) to diagnose UI stutter.
              --help, -h        Show this help and exit without launching.

            Environment variables:
              AURENA_KIOSK=1        Same as --kiosk.
              AURENA_TESTMODE=1     Same as --testmode.
              AURENA_SCREENRECORD=1 Same as --screenrecord.
              AURENA_RENDER=<mode>  Pin the X11 GL backend: egl, glx or software
                                    (default: try glx, then egl, then software).
            """);
    }

    // Single-instance guard: acquire a named mutex and hold it for the process lifetime. The first
    // launch creates it; a second launch sees createdNew == false and bows out. The OS releases the
    // mutex when the process exits or crashes, so the next launch always succeeds — no stale-state
    // cleanup needed. Runs after the macOS GStreamer re-exec so the mutex belongs to the final process
    // image, not the one that is about to be replaced.
    //
    // A restart handoff (waitForHandoff) is the one case where losing the initial race is expected rather than
    // a duplicate launch: the outgoing instance still holds the mutex for the moment it takes to shut down, so
    // instead of bowing out we wait for it to release (or exit), then take over.
    private static bool TryAcquireSingleInstanceLock(bool waitForHandoff)
    {
        singleInstanceMutex = new Mutex(true, "Aurena.SingleInstance", out var createdNew);
        if (createdNew)
        {
            return true;
        }

        if (!waitForHandoff)
        {
            return false;
        }

        try
        {
            return singleInstanceMutex.WaitOne(TimeSpan.FromSeconds(10));
        }
        catch (AbandonedMutexException)
        {
            // The outgoing instance exited without an orderly release — ownership passes to us, which is exactly
            // what the handoff wants.
            return true;
        }
    }

    // gstreamer-sharp loads its dylibs by leaf name — via .NET P/Invoke AND its own manual dlopen()
    // FuncLoader — so dyld only finds them if their directory is on DYLD_FALLBACK_LIBRARY_PATH. That
    // variable is captured by dyld at process start, so setting it from managed code is too late, and an
    // IDE or macOS can strip DYLD_* from the launched environment. So resolve where GStreamer lives,
    // and when its dir is not already on the path, set the relevant vars on the real (libc) environment
    // and re-exec this process once — guarded by a marker var to avoid looping.
    //
    // Two sources, preferred in order: a GStreamer.framework bundled inside the .app (a self-contained
    // release — needs the plugin/scanner/registry vars too, see ResolveBundledGStreamerEnv), else the
    // system (Homebrew) install used by dev builds and the same-as-Linux unbundled path. No-op on
    // Linux/Windows. Skipped under a debugger so the exec never detaches the session (the run config
    // supplies the variables for that path instead).
    private static void EnsureBundledGStreamer(string[] args)
    {
        if (!OperatingSystem.IsMacOS() || Debugger.IsAttached)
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

    private static AppBuilder BuildAvaloniaApp()
    {
        var renderingMode = ResolveRenderingMode();
        if (OperatingSystem.IsLinux())
        {
            Console.Error.WriteLine($"[Aurena] X11 rendering mode: {string.Join(", ", renderingMode)}");
        }

        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new X11PlatformOptions
            {
                RenderingMode = renderingMode
            })
            .UseSkia()
            .WithInterFont()
            .LogToTrace()
            .UseReactiveUI(_ => { });
    }

    // Prefer GLX on X11 — EGL/GLES configures the GL surface differently and breaks BoxShadow blur
    // compositing (shadows collapse to hard black rectangles in borderless kiosk windows). EGL is kept
    // as a fallback for the Pi's V3D under Xwayland, then software below that. AURENA_RENDER is a
    // supported override that pins a single backend (egl/glx/software) — set it in the kiosk session
    // env to re-test which path a given machine can actually drive (e.g. after a Mesa/OS upgrade).
    private static IReadOnlyList<X11RenderingMode> ResolveRenderingMode()
    {
        return Environment.GetEnvironmentVariable("AURENA_RENDER")?.Trim().ToLowerInvariant() switch
        {
            "egl" => [X11RenderingMode.Egl],
            "glx" => [X11RenderingMode.Glx],
            "software" => [X11RenderingMode.Software],
            _ => [X11RenderingMode.Glx, X11RenderingMode.Egl, X11RenderingMode.Software]
        };
    }

    // The directory holding GStreamer's dylibs (goes on DYLD_FALLBACK_LIBRARY_PATH) plus any extra env
    // vars a given source needs. Extra is empty for a system install; the bundled framework adds plugin
    // path / scanner / registry (see ResolveBundledGStreamerEnv).
    private readonly record struct GStreamerEnv(string LibDir, IReadOnlyList<(string Name, string Value)> Extra);
}
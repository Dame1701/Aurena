// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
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
        EnsureMacGStreamerLibraryPath(args);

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

        if (!TryAcquireSingleInstanceLock())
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

    // Single-instance guard: acquire a named mutex and hold it for the process lifetime. The first
    // launch creates it; a second launch sees createdNew == false and bows out. The OS releases the
    // mutex when the process exits or crashes, so the next launch always succeeds — no stale-state
    // cleanup needed. Runs after the macOS GStreamer re-exec so the mutex belongs to the final process
    // image, not the one that is about to be replaced.
    private static bool TryAcquireSingleInstanceLock()
    {
        singleInstanceMutex = new Mutex(initiallyOwned: true, "Aurena.SingleInstance", out var createdNew);
        return createdNew;
    }

    // macOS playback uses the system (Homebrew) GStreamer, the same model as Linux. gstreamer-sharp
    // loads its dylibs by leaf name — via .NET P/Invoke AND its own manual dlopen() FuncLoader — and
    // dyld only searches Homebrew's libdir if it is on DYLD_FALLBACK_LIBRARY_PATH. That variable is
    // captured by dyld at process start, so setting it from managed code is too late, and an IDE or
    // macOS can strip DYLD_* from the launched environment. So when it is not already in place, set it
    // on the real (libc) environment and re-exec this process once — guarded by a marker var to avoid
    // looping. No-op on Linux/Windows. Skipped under a debugger so the exec never detaches the session
    // (the run config supplies the variable for that path instead).
    private static void EnsureMacGStreamerLibraryPath(string[] args)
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

        // Apple Silicon: /opt/homebrew/lib. Intel: /usr/local/lib.
        var libDir = Array.Find(["/opt/homebrew/lib", "/usr/local/lib"], Directory.Exists);
        if (libDir is null)
        {
            return;
        }

        var fallback = Environment.GetEnvironmentVariable("DYLD_FALLBACK_LIBRARY_PATH");
        if (fallback is not null && Array.IndexOf(fallback.Split(':'), libDir) >= 0)
        {
            return;
        }

        var exe = Environment.ProcessPath;
        if (exe is null)
        {
            return;
        }

        // setenv updates the real libc environment (Environment.SetEnvironmentVariable only touches a
        // managed cache), so the re-exec'd image inherits the new search path.
        setenv("DYLD_FALLBACK_LIBRARY_PATH", string.IsNullOrEmpty(fallback) ? libDir : $"{libDir}:{fallback}", 1);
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
            .With(new X11PlatformOptions { RenderingMode = renderingMode })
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
}
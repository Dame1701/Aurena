// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

/// <summary>
/// The process entry logic shared by every platform head. A head is a thin executable that only
/// calls <see cref="Run"/>; everything else — single-instance guard, GStreamer re-exec, Avalonia
/// start-up — lives here so each platform builds the same app.
/// </summary>
public static class AurenaHost
{
    // Held for the whole process lifetime to enforce single-instance — see TryAcquireSingleInstanceLock.
    // Kept in a static field so the GC does not finalize the mutex (releasing it) while the app runs.
    private static Mutex? singleInstanceMutex;

    /// <summary>
    ///     What this process's platform head contributed; empty until <see cref="Run" /> is given one, which
    ///     is also what the designer previewer sees.
    /// </summary>
    internal static PlatformIntegration Platform { get; private set; } = new();

    /// <summary>
    ///     Runs the app to completion on the calling (main, STA) thread. <paramref name="platform" /> is what
    ///     the calling head adds for its own operating system; a head with nothing to add passes none.
    /// </summary>
    public static void Run(string[] args, PlatformIntegration? platform = null)
    {
        Platform = platform ?? new PlatformIntegration();

        // --help must short-circuit before any startup side effect (log dir, GStreamer re-exec,
        // single-instance mutex) so it stays a pure query that never touches the machine.
        if (args.Any(arg => arg is "--help" or "-h" or "/?"))
        {
            PrintHelp();
            return;
        }

        Platform.BeforeStart?.Invoke(args);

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

    /// <summary>The Avalonia app builder, public so a head can expose it to the designer previewer.</summary>
    public static AppBuilder BuildAvaloniaApp()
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
}
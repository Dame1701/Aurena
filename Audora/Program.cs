// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Logging;
using ReactiveUI.Avalonia;
using Serilog;

namespace Audora;

internal sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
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

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is TaskCanceledException ||
                e.ExceptionObject is AggregateException { InnerException: TaskCanceledException })
            {
                Environment.Exit(0);
                return;
            }

            // Log fatal exceptions. Log.Logger may be a no-op if the crash happened
            // before App.axaml.cs configured the logger, but if it is set up the
            // exception will land in the file.
            if (e.ExceptionObject is Exception ex)
            {
                Log.Fatal(ex, "Unhandled exception — terminating: {IsTerminating}", e.IsTerminating);
                Log.CloseAndFlush();
            }
        };

        BuildAvaloniaApp()
            .StartWithClassicDesktopLifetime(args);
    }

    private static AppBuilder BuildAvaloniaApp()
    {
        var renderingMode = ResolveRenderingMode();
        Console.Error.WriteLine($"[Audora] X11 rendering mode: {string.Join(", ", renderingMode)}");

        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new X11PlatformOptions { RenderingMode = renderingMode })
            .UseSkia()
            .WithInterFont()
            .LogToTrace(LogEventLevel.Warning)
            .UseReactiveUI(_ => { });
    }

    // Prefer GLX on X11 — EGL/GLES configures the GL surface differently and breaks BoxShadow blur
    // compositing (shadows collapse to hard black rectangles in borderless kiosk windows). EGL is kept
    // as a fallback for the Pi's V3D under Xwayland, then software below that. AUDORA_RENDER is a
    // supported override that pins a single backend (egl/glx/software) — set it in the kiosk session
    // env to re-test which path a given machine can actually drive (e.g. after a Mesa/OS upgrade).
    private static IReadOnlyList<X11RenderingMode> ResolveRenderingMode() =>
        Environment.GetEnvironmentVariable("AUDORA_RENDER")?.Trim().ToLowerInvariant() switch
        {
            "egl" => [X11RenderingMode.Egl],
            "glx" => [X11RenderingMode.Glx],
            "software" => [X11RenderingMode.Software],
            _ => [X11RenderingMode.Glx, X11RenderingMode.Egl, X11RenderingMode.Software]
        };
}
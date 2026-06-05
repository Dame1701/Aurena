// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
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
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Prefer EGL (GLES) on X11 — the reliable GPU path for the Pi's V3D under Xwayland.
            // GLX then software are kept as fallbacks. Harmless on desktop GPUs.
            .With(new X11PlatformOptions
            {
                RenderingMode = [X11RenderingMode.Egl, X11RenderingMode.Glx, X11RenderingMode.Software]
            })
            .UseSkia()
            .WithInterFont()
            .LogToTrace(LogEventLevel.Warning)
            .UseReactiveUI(_ => { });
    }
}
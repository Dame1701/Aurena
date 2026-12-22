// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using System.Reflection;
using Aurena.Audio;
using Aurena.OsIntegration;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace Aurena;

/// <summary>
///     The mirror of <see cref="StartupOrchestrator" />: puts the splash back up, says what is being done,
///     and does it in an order that can be watched.
///     <para>
///         Quitting is not instant and never was — measured on macOS it is half a second to a second of
///         detaching the shell's logical tree, plus up to another second giving the output device back. What
///         changed is that none of it used to be visible: the window sat frozen and then the Dock icon
///         lingered, which on a slow machine is indistinguishable from a hang.
///     </para>
///     <para>
///         The order is chosen so the slow work happens while the UI thread is still free. The device
///         restore is awaited off-thread, so the splash stays fully live through it; only the final window
///         teardown blocks, and the spinner that covers it is driven by the compositor rather than the
///         dispatcher (see <see cref="SplashWindow.StartSpinner" />).
///     </para>
/// </summary>
internal static class ShutdownOrchestrator
{
    // Every route out — the macOS app menu, Cmd+Q, the window's close button — lands here, and the last two
    // arrive as a cancelled close that is then re-issued. So the sequence has to be able to say "already
    // running" rather than start a second one, and the window handler has to be able to ask.
    private static int _started;

    // What one service may take before it is left behind, and what all of them together may take. Sized
    // against a quit the user is watching: almost every service stops instantly, so these are what a
    // misbehaving one costs, not what shutdown normally spends.
    private static readonly TimeSpan PerServiceStopTimeout = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan StopBudget = TimeSpan.FromSeconds(2);

    // The least time the splash is left on screen. The sequence below is only as slow as the work it
    // finds, and an app that has just started has almost none — empty queues, nothing to write down, no
    // device held — so it measured 40-50 ms end to end against 75-105 ms after a real session. That is
    // two or three frames for a window created, shown and torn down inside them, and macOS often never
    // presents it at all: Shutdown() drops the window before the render thread's commit reaches the
    // window server, so the splash the quit exists to show flickers or simply never appears. Free on any
    // quit already slower than this, which is the ones that had something to say.
    private static readonly TimeSpan MinimumSplashTime = TimeSpan.FromMilliseconds(350);

    internal static bool IsRunning => Volatile.Read(ref _started) != 0;

    /// <summary>
    ///     Starts the shutdown sequence, once. Returns false if it was already under way, which is the
    ///     window's cue to let its close proceed rather than cancel it again.
    /// </summary>
    internal static bool TryBegin(IClassicDesktopStyleApplicationLifetime desktop, IServiceProvider? services)
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
        {
            return false;
        }

        // Not awaited: this is called from a window's Closing handler and from a menu click, neither of
        // which can await. Faults are caught inside and end in the same Shutdown call.
        _ = RunAsync(desktop, services);
        return true;
    }

    private static async Task RunAsync(IClassicDesktopStyleApplicationLifetime desktop, IServiceProvider? services)
    {
        // Timed and logged per step. A quit that feels slow is the one complaint no stack trace ever
        // explains after the fact, and these lines say which part it was.
        var started = Stopwatch.StartNew();
        Log.Logger.Information("Shutdown: starting");

        var splash = ShowSplash(desktop);
        var onScreen = Stopwatch.StartNew();

        // Set before the first frame is committed, so the status line is never seen empty.
        splash?.ViewModel!.Status = services is null ? "Closing…" : "Finishing background work…";

        // Start-up never finished, so nothing was started and nothing took the device. Both steps are
        // skipped rather than run against a half-built container — going through the audio one would
        // *build* the coordinator, taking the device in order to give it straight back.
        if (services is not null)
        {
            await StopBackgroundWorkAsync(services);

            // Before the audio device, and with no status line of its own: clearing an info centre and
            // releasing a bus name are fire-and-forget on every platform, so this is over before the
            // previous status has finished being read.
            ReleaseOsIntegration(services);

            splash?.ViewModel!.Status = "Releasing the audio device…";
            await ReleaseAudioAsync(services);
        }

        splash?.ViewModel!.Status = "Closing…";

        // Let the new status paint before the teardown takes the UI thread away for the rest of the quit.
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        // Then hold the floor, with "Closing…" of all the statuses the one worth being left reading:
        // closing the windows is what happens next, and is itself half a second to a second of it.
        var hold = splash is null || onScreen.Elapsed > MinimumSplashTime
            ? TimeSpan.Zero
            : MinimumSplashTime - onScreen.Elapsed;

        if (hold > TimeSpan.Zero)
        {
            await Task.Delay(hold);
        }

        // The hold is reported apart from the rest: the other numbers here are measurements of work, and
        // a profile that silently included a deliberate wait would be read as the quit getting slower.
        Log.Logger.Information(
            "Shutdown: closing the windows after {Elapsed} ms ({Held} ms of it holding the splash)",
            started.ElapsedMilliseconds, (long)hold.TotalMilliseconds);
        desktop.Shutdown();
    }

    /// <summary>
    ///     Lets everything that runs in the background finish and write down what it is holding — a queue,
    ///     a mounted share, a listening socket. Bounded twice over, because a shutdown that hangs is a
    ///     worse failure than one that leaves a little work undone.
    /// </summary>
    private static async Task StopBackgroundWorkAsync(IServiceProvider services)
    {
        try
        {
            var stopping = Stopwatch.StartNew();
            var report = await HostedServiceShutdown.StopAllAsync(
                services.GetServices<IHostedService>(), PerServiceStopTimeout, StopBudget);

            Log.Logger.Information(
                "Shutdown: stopped {Stopped} background service(s) in {Elapsed} ms "
                + "({Unfinished} unfinished, {Faulted} faulted)",
                report.Stopped.Count, stopping.ElapsedMilliseconds,
                report.Unfinished.Count, report.Faulted.Count);
        }
        catch (Exception ex)
        {
            Log.Logger.Error(ex, "Shutdown: stopping background work failed — quitting anyway");
        }
    }

    private static void ReleaseOsIntegration(IServiceProvider services)
    {
        try
        {
            services.ReleaseOsIntegrationSurfaces();
        }
        catch (Exception ex)
        {
            // A surface that will not let go is not a reason to refuse to quit — the OS drops both the
            // now-playing entry and the power assertion when the process goes anyway.
            Log.Logger.Error(ex, "Shutdown: releasing the OS integration failed — quitting anyway");
        }
    }

    private static async Task ReleaseAudioAsync(IServiceProvider services)
    {
        try
        {
            var releasing = Stopwatch.StartNew();
            await services.ReleaseAudioDevicesAsync();
            Log.Logger.Information("Shutdown: released the audio device in {Elapsed} ms",
                releasing.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            // A device that will not come back is not a reason to refuse to quit; the user is already on
            // their way out and the next run recovers what it can from what was written down.
            Log.Logger.Error(ex, "Shutdown: releasing the audio device failed — quitting anyway");
        }
    }

    /// <summary>
    ///     Puts the splash up over the main window and gets it painted before anything blocks. The main
    ///     window is deliberately left where it is: a window that vanishes the instant you press Cmd+Q and
    ///     then leaves the process running is its own kind of confusing.
    /// </summary>
    private static SplashWindow? ShowSplash(IClassicDesktopStyleApplicationLifetime desktop)
    {
        try
        {
            var splash = new SplashWindow();
            splash.SuppressFade();

            // Centred on the shell rather than on the screen, unlike start-up's: there is a window this
            // time, and the splash is reporting on what it is doing.
            if (desktop.MainWindow is { } owner)
            {
                splash.CentreOn(owner);
            }

            var viewModel = splash.ViewModel!;
            viewModel.Version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? string.Empty;
            viewModel.Subtitle = "Shutting down";
            viewModel.IsBusy = true;

            splash.Show();
            return splash;
        }
        catch (Exception ex)
        {
            // Quitting must not depend on being able to say so.
            Log.Logger.Error(ex, "Shutdown: could not show the shutdown splash — quitting anyway");
            return null;
        }
    }
}

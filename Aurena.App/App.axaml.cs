// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reflection;
using System.Runtime.InteropServices;
using Aurena.Audio;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Hosts.Backup;
using Aurena.Hosts.Library;
using Aurena.Hosts.Scan;
using Aurena.Infrastructure;
using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Services;
using Aurena.Onboarding;
using Aurena.OsIntegration;
using Aurena.Themes;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Editors;
using Aurena.Workflow;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Rendering;
using Avalonia.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;

namespace Aurena;

public class App : Application
{

    // Single live About window, shown non-modally over the main window. Reused (re-activated) on a
    // second click rather than spawning a duplicate, and cleared on close so it can reopen.
    private AboutWindow? _aboutWindow;
    // Keeps the ServiceProvider — and therefore every singleton it owns — alive for the application
    // lifetime. Singletons not otherwise reachable through the UI object graph (the message bus, its
    // bus-only subscribers such as SettingsPersistenceService, and the hosted services) are rooted only
    // by the container, so dropping this reference would let them be collected and silently stop working.
    // Null also means "start-up has not got far enough to have anything to shut down", which is what the
    // Quit route reads it for, so it is set the moment start-up hands the provider over rather than when
    // start-up finishes — see SplashStartupView.ShowMainWindowAsync.
    private IServiceProvider? _services;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        // Override the Semi.Avalonia accent colour with the desktop-environment
        // accent if available (currently reads KDE kdeglobals).

        AccentColourService.TryApplyPlatformAccent(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Signal Avalonia that framework init is complete before any async work.
        base.OnFrameworkInitializationCompleted();

        AurenaHost.Platform.FrameworkInitialised?.Invoke();

        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        var kioskMode = IsKioskMode(desktop.Args);
        var testMode = IsTestMode(desktop.Args);
        var screenRecordMode = IsScreenRecordMode(desktop.Args);
        var renderDiagnostics = IsRenderDiagnosticsMode(desktop.Args);

        // The Pi's V3D GPU can't render Skia's BoxShadow blur (it shows as a hard black rectangle) and
        // software rendering is too slow, so kiosk drops blurred shadows for the panels' flat borders.
        // Desktop keeps the blur.
        Resources["AurenaDialogShadow"] = kioskMode ? new BoxShadows() : BoxShadows.Parse("7 7 19 2 #A0000000");

        // Touch kiosk has no physical keyboard: give every TextBox an on-screen-keyboard button.
        if (kioskMode)
        {
            OnScreenKeyboardExtensions.EnableGlobally(this);
        }

        Directory.CreateDirectory(AurenaPaths.DataDirectory);

        var configuration = StartupBootstrap.LoadConfiguration();

        // Hand off from the bootstrap logger to the configured one, then retire bootstrap.log —
        // startup got past the settings load, so anything worth keeping now goes to the real sinks.
        var configuredLogger = StartupBootstrap.BuildSerilogLogger(configuration);
        Log.CloseAndFlush();
        Log.Logger = configuredLogger;
        StartupBootstrap.TryDeleteBootstrapLog();

        // Apply a restore the user staged on a previous run, before any DbContext opens or cache hydrates —
        // the file is swapped while nothing holds it, then normal startup loads everything from the restored
        // database. A failed swap has already rolled back to the original database, so we log and carry on.
        try
        {
            if (DatabaseRestore.ApplyPendingRestore())
            {
                Log.Logger.Information("Restored the database from a staged backup");
            }
        }
        catch (Exception ex)
        {
            Log.Logger.Error(ex, "Staged database restore failed; continuing on the existing database");
        }

        // Seed the bundled example skins into the data folder before services (and the skin service) are
        // built, so they appear in the Appearance picker on first launch.
        StartupBootstrap.SeedBundledSkins();

        // Apply the saved light/dark variant from config BEFORE the splash is created, so it opens in
        // the correct theme. Otherwise the splash shows in the App.axaml default (Dark) and visibly
        // flips once ThemesEditorViewModel restores the persisted mode much later in startup.
        StartupBootstrap.ApplyPersistedThemeVariant(this, configuration);

        var splash = new SplashWindow();
        desktop.MainWindow = splash;
        splash.Show();
        var dataContext = splash.DataContext as SplashWindowViewModel;

        dataContext?.Version = Assembly.GetExecutingAssembly().GetName().Version?.ToString()!;

        var collection = new ServiceCollection();

        Log.Logger.Information(
            "Aurena starting — OS: {OS} | Runtime: {Runtime} | Architecture: {Arch} | BaseDir: {BaseDir}",
            Environment.OSVersion,
            Environment.Version,
            RuntimeInformation.ProcessArchitecture,
            AppContext.BaseDirectory);

        var activeModes = new[]
            {
                kioskMode ? "kiosk" : null,
                testMode ? "testmode" : null,
                screenRecordMode ? "screenrecord" : null
            }
            .Where(mode => mode is not null);
        Log.Logger.Information(
            "Startup options: {Options}",
            string.Join(", ", activeModes) is { Length: > 0 } set ? set : "(none)");

        Log.Logger.Debug("Registering services");

        collection.AddLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddSerilog(dispose: true);
        });

        collection.AddAurenaData();
        // The workflow engine, wired but inert: no plugin registers a node yet, so its queue stays empty and
        // its migration just creates empty tables. Dark-build contract (docs/workflow-engine-plan.md §14).
        collection.AddWorkflowEngine();
        AurenaHost.Platform.RegisterServices?.Invoke(collection);
        collection.AddServices(configuration);
        collection.AddAudioEngine();
        collection.AddUiServices();
        collection.AddViewModels();
        collection.AddEditors();

        collection.AddSingleton<IConfiguration>(configuration);
        collection.AddSingleton(new AppEnvironment(kioskMode, testMode));

        Log.Logger.Debug("Media engine configured: GStreamer");

        var view = new SplashStartupView(splash, dataContext, desktop, kioskMode, screenRecordMode,
            renderDiagnostics, services => _services = services);
        var orchestrator = new StartupOrchestrator(
            collection,
            DataTemplates,
            Path.Combine(AurenaPaths.BundledPayloadDirectory, "Plugins"),
            view);

        // Run the order-dependent startup off the UI thread so plugin scanning, the provider build and
        // hosted-service startup don't block the splash from painting/animating.
        _ = Task.Run(async () =>
        {
            try
            {
                // The provider arrives through the view (above) as soon as the hosted services are
                // running; by the time this returns the window is already up and _services long set.
                await orchestrator.RunAsync();
            }
            catch (Exception ex)
            {
                Log.Logger.Fatal(ex, "Fatal error during startup");
                throw;
            }
        });
    }

    private static bool IsKioskMode(string[]? args)
    {
        return (args?.Any(arg => string.Equals(arg, "--kiosk", StringComparison.OrdinalIgnoreCase)) ?? false)
               || string.Equals(Environment.GetEnvironmentVariable("AURENA_KIOSK"), "1", StringComparison.Ordinal);
    }

    // Test mode swaps real appliance services (currently just Wi-Fi) for in-memory fakes so the kiosk
    // controls can be exercised on a dev box without the underlying hardware.
    private static bool IsTestMode(string[]? args)
    {
        return (args?.Any(arg => string.Equals(arg, "--testmode", StringComparison.OrdinalIgnoreCase)) ?? false)
               || string.Equals(Environment.GetEnvironmentVariable("AURENA_TESTMODE"), "1", StringComparison.Ordinal);
    }

    // Renderer diagnostics draws Avalonia's own overlays on the main window: an FPS counter, the
    // invalidated rectangles each frame, and graphs of recent layout and render times. The one way to tell
    // whether a stutter is layout work, render work, or neither — turn it on rather than guessing.
    private static bool IsRenderDiagnosticsMode(string[]? args)
    {
        return (args?.Any(arg => string.Equals(arg, "--renderdiag", StringComparison.OrdinalIgnoreCase)) ?? false)
               || string.Equals(Environment.GetEnvironmentVariable("AURENA_RENDERDIAG"), "1", StringComparison.Ordinal);
    }

    // Screen-record mode opens the main window at a fixed 1920x1080, centred, ignoring any persisted
    // geometry — a predictable frame to capture for screen recordings.
    private static bool IsScreenRecordMode(string[]? args)
    {
        return (args?.Any(arg => string.Equals(arg, "--screenrecord", StringComparison.OrdinalIgnoreCase)) ?? false)
               || string.Equals(Environment.GetEnvironmentVariable("AURENA_SCREENRECORD"), "1", StringComparison.Ordinal);
    }

    private void OnAboutClicked(object? sender, EventArgs e) => ShowAboutWindow();

    // Opens (or re-activates) the About window. Shared by the macOS application menu and the in-app
    // info button in the main window — the latter is the only way to reach About on Windows/Linux,
    // where the NativeMenu above does not render.
    internal void ShowAboutWindow()
    {
        if (_aboutWindow is not null)
        {
            _aboutWindow.Activate();
            return;
        }

        _aboutWindow = new AboutWindow();
        _aboutWindow.Closed += (_, _) => _aboutWindow = null;

        if ((ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow is { } owner)
        {
            _aboutWindow.Show(owner);
        }
        else
        {
            _aboutWindow.Show();
        }
    }

    private void OnQuitClicked(object? sender, EventArgs e)
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        // Through the orchestrator rather than straight to Shutdown, so the splash is up and the device is
        // given back before the windows come down. It calls Shutdown itself at the end.
        if (!ShutdownOrchestrator.TryBegin(desktop, _services))
        {
            desktop.Shutdown();
        }
    }

    // The splash/window side of startup: marshals status updates to the UI thread and, once services
    // are ready, builds and reveals the main window. The orchestrator drives this through IStartupView.
    private sealed class SplashStartupView(SplashWindow splash,
        SplashWindowViewModel? dataContext,
        IClassicDesktopStyleApplicationLifetime desktop,
        bool kioskMode,
        bool screenRecordMode,
        bool renderDiagnostics,
        Action<IServiceProvider> onServicesReady)
        : IStartupView
    {

        public void ReportStatus(string status)
        {
            if (dataContext is not null)
            {
                Dispatcher.UIThread.Post(() => dataContext.Status = status);
            }
        }

        public async Task ShowMainWindowAsync(IServiceProvider services)
        {
            // Before any window work: this is the earliest point the answer to "is there anything to shut
            // down?" is yes — the hosted services are running and the audio path is live. Left until the
            // orchestrator returned instead, it stayed null through the splash fade-out, the window
            // fade-in and the first-run tour: a second or more with the shell on screen and clickable,
            // in which the menu's Quit stopped nothing and left the device to the ProcessExit backstop.
            onServicesReady(services);

            await Dispatcher.UIThread.InvokeAsync((Func<Task>)(async () =>
            {
                try
                {
                    Log.Logger.Debug("Resolving optional services");
                    _ = services.GetService<IAlbumArtworkCacheService>();
                    _ = services.GetRequiredService<ISettingsPersistenceService>();
                    // Sibling bus subscriber that writes secrets to the OS credential store; rooted here
                    // for the same reason — so its subscriptions are active before any settings edit.
                    _ = services.GetRequiredService<ISecretPersistenceService>();
                    services.ActivateAudioServices();
                    // Bus subscriber that keeps the live MediaScanSettings current — nothing else pulls it in.
                    _ = services.GetRequiredService<MediaScanSettingsCoordinator>();
                    // Same pattern for the backup settings the automatic-backup scheduler reads.
                    _ = services.GetRequiredService<BackupSettingsCoordinator>();
                    // And the delete-to-Trash preference the FileRemover reads on every album/podcast delete.
                    _ = services.GetRequiredService<DeletionSettingsCoordinator>();
                    // And the pair that project onto the OS's own now-playing surface and hold the machine
                    // awake while playing — both inert until their settings are switched on.
                    services.ActivateOsIntegration();
                    // And the one-shot onboarding-completion flag the first-run wizard's trigger reads —
                    // active before the window shows so it catches the first pool the user adds.
                    _ = services.GetRequiredService<OnboardingCompletionCoordinator>();

                    // Apply the persisted skin before the main window is built, so its colours/fonts and
                    // transport position are already in place — no post-open repaint. Resources are loaded
                    // and we are on the UI thread here.
                    var themeSettings = services.GetRequiredService<IConfiguration>()
                        .GetSection(ThemeSettings.SectionName)
                        .Get<ThemeSettings>();
                    var skinService = services.GetRequiredService<ISkinService>();
                    skinService.Apply(themeSettings?.SkinName);

                    // Scale the type + height tokens before any view loads: a user setting overrides the
                    // active skin's suggested scale, else 1.0. Startup-only (StaticResource consumers bake at
                    // load), so a later change is picked up on relaunch.
                    if (Current is { } currentApp)
                    {
                        UiScaleService.Apply(currentApp, themeSettings?.UiScale ?? skinService.SkinUiScale);
                    }

                    if (dataContext is not null)
                    {
                        dataContext.Status = "Initialising UI...";
                    }

                    Log.Logger.Debug("Resolving MainWindowViewModel");
                    var vm = services.GetRequiredService<MainWindowViewModel>();

                    Log.Logger.Debug("Creating main window");

                    // Decorations are settled here, before the window is ever shown, and never touched again:
                    // adding the title bar to an already-mapped window leaves the macOS backend reporting the
                    // whole frame as the client area, so the shell is arranged from the frame's top edge and
                    // the top of it — the transport, in a skin that puts it there — is drawn behind the title
                    // bar until some later real resize makes the backend report again. The window comes up at
                    // Opacity 0 behind the splash either way, so there is nothing to hide by showing it bare.
                    // Kiosk stays undecorated: it is borderless fullscreen and has no frame to draw.
                    var mainWindow = new MainWindowView
                    {
                        DataContext = vm,
                        Opacity = 0,
                        WindowDecorations = kioskMode ? WindowDecorations.None : WindowDecorations.Full
                    };

                    var restoreMini = false;
                    if (kioskMode)
                    {
                        mainWindow.WindowState = WindowState.FullScreen;
                    }
                    else if (screenRecordMode)
                    {
                        // Fixed, centred 1920x1080 frame for screen recording — persisted geometry is
                        // deliberately ignored so the capture region is always the same.
                        mainWindow.Width = 1920;
                        mainWindow.Height = 1080;
                        mainWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    }
                    else
                    {
                        // Reopen where and how it was last left (kiosk stays fullscreen, so no geometry to
                        // restore). In mini mode the full geometry is persisted and re-entered below.
                        restoreMini = WindowStatePersistence.Apply(
                            mainWindow,
                            "main",
                            true,
                            () => mainWindow.IsInMiniMode,
                            () => mainWindow.FullSize);
                    }

                    if (renderDiagnostics)
                    {
                        mainWindow.RendererDiagnostics.DebugOverlays =
                            RendererDebugOverlays.Fps
                            | RendererDebugOverlays.DirtyRects
                            | RendererDebugOverlays.LayoutTimeGraph
                            | RendererDebugOverlays.RenderTimeGraph;
                    }

                    desktop.MainWindow = mainWindow;

                    // The other way out: the window's own close button, which with the default
                    // OnLastWindowClose shutdown mode ends the app without ever passing the Quit menu item.
                    // Cancel that first close and re-issue it through the orchestrator, so both routes show
                    // the same thing and give the device back the same way.
                    mainWindow.Closing += (_, closing) =>
                    {
                        if (ShutdownOrchestrator.IsRunning)
                        {
                            return;
                        }

                        closing.Cancel = true;
                        ShutdownOrchestrator.TryBegin(desktop, services);
                    };

                    mainWindow.Show();

                    // Shown, so it now has a native handle — which Windows needs, because its now-playing
                    // overlay is obtained per-HWND rather than per-process. Recorded on the UI thread here so
                    // the bridge can read it from the bus lane without a hop; see OsWindowHandle.
                    OsWindowHandle.Set(mainWindow);

                    // Yield until layout and the first render pass complete
                    await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

                    // The frame is final, so the guard's first sample is a true one. It watches for the size
                    // Avalonia lays out to drifting from the size macOS reports, or the scaling changing under
                    // it — what a wake can leave behind — and resizes the window itself rather than leaving the
                    // user to drag an edge.
                    ShellWindowSizeGuard.Attach(mainWindow);

                    // Collapse into mini mode while still invisible, so the shrink from full size isn't seen.
                    // Two-phase: flip the content, let a layout pass run so the visibility bindings settle, then
                    // measure and size — otherwise the compact height is measured off the still-visible editors.
                    if (restoreMini)
                    {
                        mainWindow.BeginMiniRestore();
                        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                        await mainWindow.FinishMiniRestoreAsync();
                        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                    }

                    await Task.WhenAll(splash.FadeOutAsync(), mainWindow.FadeInAsync());
                    mainWindow.Opacity = 1;
                    splash.Close();

                    // Now the window (and its tabs — the tour's spotlight anchors) are shown, offer the
                    // first-run tour. A no-op unless this is a genuine first run (see OnboardingCoordinator).
                    await services.GetRequiredService<OnboardingCoordinator>().EvaluateAsync();

                    Log.Logger.Information("Startup complete");
                }
                catch (Exception ex)
                {
                    Log.Logger.Fatal(ex, "Fatal error resolving services or opening main window");
                    throw;
                }
            }));
        }
    }
}
// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Aurena.Appliance;
using Aurena.Audio;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.Infrastructure;
using Aurena.Infrastructure.Services;
using Aurena.Playlists;
using Aurena.Plugins;
using Aurena.Remote;
using Aurena.Subsonic;
using Aurena.Themes;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace Aurena;

public class App : Application
{
    // Strong references that prevent hosted services from being GC'd.
    // The message bus uses WeakReferences, so without this the services
    // would be collected and their event handlers would silently stop firing.
    private readonly List<IHostedService> _hostedServices = [];

    // The message bus holds subscribers by weak reference, so this field keeps the splash
    // indexing-progress handler alive for the duration of startup.
    private Action<LibraryIndexingProgressEvent>? _indexingProgressHandler;

    // Keeps the ServiceProvider alive for the application lifetime so that
    // singletons not reachable via the UI object graph (e.g. SettingsPersistenceService)
    // are not collected and lose their bus subscriptions.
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

        // NSApplication exists by now, so the Dock shows the Aurena icon even when running unbundled.
        MacDockIcon.TrySetFromAssets();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var kioskMode = IsKioskMode(desktop.Args);
            var testMode = IsTestMode(desktop.Args);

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

            var defaultSettings = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            IConfigurationRoot configuration;
            try
            {
                // The shared data folder is the source of truth for appsettings.json (user-editable, next
                // to the database). It is absent on first launch, so seed it from the default shipped
                // alongside the executable before the builder below reads it (the file is required).
                if (!File.Exists(AurenaPaths.SettingsFilePath) && File.Exists(defaultSettings))
                {
                    File.Copy(defaultSettings, AurenaPaths.SettingsFilePath);
                }

                configuration = new ConfigurationBuilder()
                    .SetBasePath(AurenaPaths.DataDirectory)
                    .AddJsonFile("appsettings.json", false, true)
                    // Env vars override the JSON file, so a single launch can disable a server without
                    // touching the shared appsettings (e.g. SubsonicServer__Enabled=false for a debug run
                    // alongside another instance that already owns the port).
                    .AddEnvironmentVariables()
                    .Build();
            }
            catch (Exception ex)
            {
                // Still on the bootstrap logger (the configured logger is built from this very file), so
                // this lands in bootstrap.log. Both paths are machine-specific, resolved at runtime.
                Log.Fatal(ex,
                    "Could not load settings from '{SettingsPath}'. Copy '{DefaultSettings}' to "
                    + "'{SettingsPath}', then relaunch Aurena.",
                    AurenaPaths.SettingsFilePath, defaultSettings);
                Log.CloseAndFlush();
                throw;
            }

            // Hand off from the bootstrap logger to the configured one, then retire bootstrap.log —
            // startup got past the settings load, so anything worth keeping now goes to the real sinks.
            var configuredLogger = BuildSerilogLogger(configuration);
            Log.CloseAndFlush();
            Log.Logger = configuredLogger;
            TryDeleteBootstrapLog();

            // Apply the kiosk's saved display resolution BEFORE the splash appears, so the session is
            // already at the final mode — otherwise the splash shows at native and ends up off-centre
            // when the mode switches under it. KWin's own config daemon isn't running on this session.
            if (kioskMode)
            {
                try
                {
                    using var displayLoggerFactory = new SerilogLoggerFactory(Log.Logger);
                    new KscreenDisplayService(displayLoggerFactory.CreateLogger<KscreenDisplayService>())
                        .ApplyPersisted();
                }
                catch (Exception ex)
                {
                    Log.Logger.Warning(ex, "Failed to apply persisted display resolution");
                }
            }

            // Apply the saved light/dark variant from config BEFORE the splash is created, so it opens in
            // the correct theme. Otherwise the splash shows in the App.axaml default (Dark) and visibly
            // flips once ThemesEditorViewModel restores the persisted mode much later in startup.
            ApplyPersistedThemeVariant(this, configuration);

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
                Environment.Is64BitProcess ? "x64" : "x86",
                AppContext.BaseDirectory);

            Log.Logger.Debug("Registering services");

            collection.AddLogging(logging =>
            {
                logging.ClearProviders();
                logging.AddSerilog(dispose: true);
            });

            collection.AddInfrastructure();
            collection.AddServices(configuration);
            collection.AddAudioEngine();
            collection.AddUiServices(testMode);
            collection.AddViewModels();
            collection.AddEditors();
            collection.AddSubsonicServer(configuration);
            collection.AddRemoteApi(configuration);
            collection.AddPlaylists();

            collection.AddSingleton<IConfiguration>(configuration);
            collection.AddSingleton(new AppEnvironment(kioskMode));

            Log.Logger.Debug("Media engine configured: GStreamer");

            Task.Run(async () =>
            {
                try
                {
                    using var pluginLoggerFactory = new SerilogLoggerFactory(Log.Logger);
                    var pluginLogger = pluginLoggerFactory.CreateLogger("PluginManager");

                    var appPath = AppContext.BaseDirectory;
                    var pluginsPath = Path.Combine(appPath, "Plugins");

                    Log.Logger.Debug("Scanning plugins from '{Path}'", pluginsPath);

                    DataTemplates.RegisterPlaylistTemplates();
                    DataTemplates.RegisterTemplate(typeof(Hosts.Scan.ScanHubViewModel), typeof(Hosts.Scan.ScanHubView));

                    await PluginManager.ScanAndRegister(
                        pluginsPath,
                        async status =>
                        {
                            if (dataContext is not null)
                            {
                                await Dispatcher.UIThread.InvokeAsync(() => dataContext.Status = status);
                            }
                        },
                        collection,
                        DataTemplates,
                        pluginLogger);

                    if (dataContext is not null)
                    {
                        await Dispatcher.UIThread.InvokeAsync(() =>
                            dataContext.Status = "Initialising services...");
                    }

                    Log.Logger.Debug("Building service provider");
                    _services = collection.BuildServiceProvider();
                    var services = _services;

                    // Show search-index build progress on the splash. The index is built inside a
                    // hosted service's StartAsync (below), which is awaited, so the splash stays up
                    // until indexing finishes. Subscribe before starting hosted services; the bus
                    // holds subscribers weakly, hence the field to keep the handler alive.
                    _indexingProgressHandler = progress => Dispatcher.UIThread.Post(() =>
                    {
                        if (dataContext is null)
                        {
                            return;
                        }

                        if (progress.Total == 0)
                        {
                            dataContext.Status = "Preparing search index...";
                        }
                        else
                        {
                            var percent = progress.Current * 100 / progress.Total;
                            dataContext.Status =
                                $"Indexing library {percent}% ({progress.Current:N0} of {progress.Total:N0})";
                        }
                    });
                    services.GetRequiredService<IMemoryMessageBus>().Subscribe(_indexingProgressHandler);

                    var hostedServices = services.GetServices<IHostedService>().ToList();

                    Log.Logger.Debug("Starting {Count} hosted services", hostedServices.Count);

                    foreach (var hostedService in hostedServices)
                    {
                        var serviceName = hostedService.GetType().Name;
                        Log.Logger.Debug("Starting hosted service: {Name}", serviceName);
                        try
                        {
                            if (dataContext is not null)
                            {
                                await Dispatcher.UIThread.InvokeAsync(() =>
                                    dataContext.Status = $"Starting {ToDisplayName(serviceName)}...");
                            }

                            await hostedService.StartAsync(CancellationToken.None);
                            _hostedServices.Add(hostedService);
                            Log.Logger.Debug("Hosted service started: {Name}", serviceName);
                        }
                        catch (Exception ex)
                        {
                            Log.Logger.Error(ex, "Hosted service failed to start: {Name}", serviceName);
                        }
                    }

                    Log.Logger.Debug("All hosted services started");

                    if (dataContext is not null)
                    {
                        await Dispatcher.UIThread.InvokeAsync(() =>
                            dataContext.Status = "Starting media engine...");
                    }

                    // Eagerly construct the media engine on this background thread so that
                    // any native initialisation failure (e.g. GStreamer not installed) is
                    // caught by the try/catch here rather than crashing the UI thread
                    // silently after the log buffer has not yet been flushed.
                    Log.Logger.Debug("Constructing media engine");
                    _ = services.GetRequiredService<IMediaPlayerEngine>();
                    Log.Logger.Debug("Media engine ready — opening main window");

                    if (kioskMode)
                    {
                        await SyncAudioOutputToBridgeAsync(services);
                    }

                    await Dispatcher.UIThread.InvokeAsync((Func<Task>)(async () =>
                    {
                        try
                        {
                            Log.Logger.Debug("Resolving optional services");
                            _ = services.GetService<IAlbumArtworkCacheService>();
                            _ = services.GetRequiredService<ISettingsPersistenceService>();
                            services.ActivateAudioServices();

                            if (dataContext is not null)
                            {
                                dataContext.Status = "Initialising UI...";
                            }

                            Log.Logger.Debug("Resolving MainWindowViewModel");
                            var vm = services.GetRequiredService<MainWindowViewModel>();

                            Log.Logger.Debug("Creating main window");
                            var mainWindow = new MainWindowView
                            {
                                DataContext = vm,
                                Opacity = 0,
                                WindowDecorations = WindowDecorations.None
                            };

                            if (kioskMode)
                            {
                                mainWindow.WindowState = WindowState.FullScreen;
                            }

                            desktop.MainWindow = mainWindow;
                            mainWindow.Show();

                            // Yield until layout and the first render pass complete
                            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

                            // Restore frame while content is still at Opacity=0 so the snap is invisible.
                            // Kiosk mode stays borderless fullscreen — no frame to restore.
                            if (!kioskMode)
                            {
                                mainWindow.WindowDecorations = WindowDecorations.Full;
                            }

                            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

                            await Task.WhenAll(splash.FadeOutAsync(), mainWindow.FadeInAsync());
                            mainWindow.Opacity = 1;
                            splash.Close();

                            Log.Logger.Information("Startup complete");
                        }
                        catch (Exception ex)
                        {
                            Log.Logger.Fatal(ex, "Fatal error resolving services or opening main window");
                            throw;
                        }
                    }));
                }
                catch (Exception ex)
                {
                    Log.Logger.Fatal(ex, "Fatal error during startup");
                    throw;
                }
            });
        }
    }

    // Mirrors ThemesEditorViewModel.ApplyThemeVariant — kept here for the pre-splash apply so the
    // saved Mode ("System"/"Light"/"Dark") maps to the same variant the editor would later restore.
    private static void ApplyPersistedThemeVariant(Application app, IConfiguration configuration)
    {
        var themeSettings = configuration.GetSection(ThemeSettings.SectionName).Get<ThemeSettings>()
                            ?? new ThemeSettings();

        app.RequestedThemeVariant = themeSettings.Mode switch
        {
            "Light" => ThemeVariant.Light,
            "System" => ThemeVariant.Default,
            _ => ThemeVariant.Dark
        };
    }

    private static Logger BuildSerilogLogger(IConfiguration configuration)
    {
        var logConfig = new LoggerConfiguration();

        // Map existing Logging:LogLevel entries to Serilog levels
        var defaultLevel = configuration.GetValue("Logging:LogLevel:Default", "Debug");
        logConfig.MinimumLevel.Is(ToSerilogLevel(defaultLevel));

        foreach (var entry in configuration.GetSection("Logging:LogLevel").GetChildren()
                     .Where(c => c.Key != "Default" && c.Value is not null))
        {
            logConfig.MinimumLevel.Override(entry.Key, ToSerilogLevel(entry.Value!));
        }

        logConfig.WriteTo.Debug();

        // Conditionally add file sink
        var fileSection = configuration.GetSection("FileLogging");
        if (fileSection.GetValue<bool>("Enabled"))
        {
            var path = fileSection["Path"];
            if (string.IsNullOrWhiteSpace(path))
            {
                path = Path.Combine(AurenaPaths.LogDirectory, "aurena-.log");
            }

            var rollingInterval = fileSection.GetValue("RollingInterval", RollingInterval.Day);
            var retainedCount = fileSection.GetValue("RetainedFileCountLimit", 7);

            logConfig.WriteTo.File(
                path,
                rollingInterval: rollingInterval,
                retainedFileCountLimit: retainedCount,
                buffered: false); // flush each line immediately so logs survive a hard crash

            // Write to debug output immediately so the path is visible before the
            // global logger is fully wired up, and after so it appears in the file too.
            var resolvedPath = path.Replace("-.log", $"-{DateTime.Now:yyyyMMdd}.log");
            Debug.WriteLine($"[Aurena] File logging enabled → {resolvedPath}");
        }

        return logConfig.CreateLogger();
    }

    // The bootstrap logger (Program.Main) has been flushed and replaced by the time this runs, so its
    // file handle is released and the file can go. Best-effort: a leftover bootstrap.log is harmless.
    private static void TryDeleteBootstrapLog()
    {
        try
        {
            if (File.Exists(AurenaPaths.BootstrapLogFilePath))
            {
                File.Delete(AurenaPaths.BootstrapLogFilePath);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    // Tell the PCM bridge which sink to target from boot. aurena-run has already set the default sink, but
    // the bridge has to be born routing there explicitly — pipewire won't default-route to an unavailable
    // (no-ELD) HDMI sink. Runs after the engine is constructed (so it's subscribed) and kiosk-only.
    private static async Task SyncAudioOutputToBridgeAsync(IServiceProvider services)
    {
        try
        {
            var outputs = await services.GetRequiredService<IAudioOutputService>().GetOutputsAsync();
            if (outputs.FirstOrDefault(o => o.IsDefault) is { } active)
            {
                services.GetRequiredService<IMemoryMessageBus>().Publish(new AudioOutputDeviceChangedEvent(active.Id));
            }
        }
        catch (Exception ex)
        {
            Log.Logger.Warning(ex, "Failed to sync initial audio output to the bridge");
        }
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

    private static string ToDisplayName(string typeName)
    {
        var name = typeName.Replace("Service", "").Replace("HostedService", "").Trim();
        var result = Regex.Replace(name, "([a-z])([A-Z])", "$1 $2");
        return result;
    }

    private static LogEventLevel ToSerilogLevel(string melLevel)
    {
        return melLevel switch
        {
            "Trace" => LogEventLevel.Verbose,
            "Information" => LogEventLevel.Information,
            "Warning" => LogEventLevel.Warning,
            "Error" => LogEventLevel.Error,
            "Critical" => LogEventLevel.Fatal,
            "None" => LogEventLevel.Fatal,
            _ => LogEventLevel.Debug
        };
    }

    // Single live About window, shown non-modally over the main window. Reused (re-activated) on a
    // second click rather than spawning a duplicate, and cleared on close so it can reopen.
    private AboutWindow? _aboutWindow;

    private void OnAboutClicked(object? sender, EventArgs e)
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
        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}
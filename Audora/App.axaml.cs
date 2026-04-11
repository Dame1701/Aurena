// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Audora.Core.Services;
using Audora.Infrastructure;
using Audora.Infrastructure.Services;
using Audora.Plugins;
using Audora.Subsonic;
using Audora.Themes;
using Audora.UI;
using Audora.UI.Editors;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace Audora;

public class App : Application
{
    // Strong references that prevent hosted services from being GC'd.
    // The message bus uses WeakReferences, so without this the services
    // would be collected and their event handlers would silently stop firing.
    private readonly List<IHostedService> _hostedServices = [];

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

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var splash = new SplashWindow();
            desktop.MainWindow = splash;
            splash.Show();
            var dataContext = splash.DataContext as SplashWindowViewModel;

            var configuration = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", false, true)
                .Build();

            var collection = new ServiceCollection();

            Log.Logger = BuildSerilogLogger(configuration);

            Log.Logger.Information(
                "Audora starting — OS: {OS} | Runtime: {Runtime} | Architecture: {Arch} | BaseDir: {BaseDir}",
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
            collection.AddUiServices();
            collection.AddViewModels();
            collection.AddEditors();
            collection.AddSubsonicServer(configuration);

            collection.AddSingleton<IConfiguration>(configuration);

            Log.Logger.Debug("Media engine configured: {Engine}",
                configuration["MediaEngine:Engine"] ?? "VLC (default)");

            Task.Run(async () =>
            {
                try
                {
                    using var pluginLoggerFactory = new SerilogLoggerFactory(Log.Logger);
                    var pluginLogger = pluginLoggerFactory.CreateLogger("PluginManager");

                    var pluginsPath = Path.GetFullPath("Plugins");
                    Log.Logger.Debug("Scanning plugins from '{Path}'", pluginsPath);

                    PluginManager.ScanAndRegister(
                        "Plugins",
                        status =>
                        {
                            if (dataContext is not null)
                            {
                                dataContext.Status = status;
                            }
                        },
                        collection,
                        DataTemplates,
                        pluginLogger);

                    Log.Logger.Debug("Building service provider");
                    _services = collection.BuildServiceProvider();
                    var services = _services;

                    var hostedServiceDescriptors = collection
                        .Where(s => s.ServiceType == typeof(IHostedService))
                        .ToList();

                    Log.Logger.Debug("Starting {Count} hosted services", hostedServiceDescriptors.Count);

                    foreach (var descriptor in hostedServiceDescriptors)
                    {
                        var serviceName = descriptor.ImplementationType?.Name ?? "unknown";
                        Log.Logger.Debug("Starting hosted service: {Name}", serviceName);
                        try
                        {
                            IHostedService hostedService;
                            if (descriptor.ImplementationFactory != null)
                            {
                                hostedService = (IHostedService)descriptor.ImplementationFactory(services);
                            }
                            else if (descriptor.ImplementationInstance != null)
                            {
                                hostedService = (IHostedService)descriptor.ImplementationInstance;
                            }
                            else
                            {
                                pluginLogger.LogWarning(
                                    "Hosted service descriptor for {Type} has no factory or instance — skipping",
                                    serviceName);
                                continue;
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

                    // Eagerly construct the media engine on this background thread so that
                    // any native initialisation failure (e.g. GStreamer not installed) is
                    // caught by the try/catch here rather than crashing the UI thread
                    // silently after the log buffer has not yet been flushed.
                    Log.Logger.Debug("Constructing media engine");
                    _ = services.GetRequiredService<IMediaPlayerEngine>();
                    Log.Logger.Debug("Media engine ready — opening main window");

                    Dispatcher.UIThread.Post(() =>
                    {
                        try
                        {
                            Log.Logger.Debug("Resolving optional services");
                            _ = services.GetService<IAlbumArtworkCacheService>();
                            _ = services.GetRequiredService<SettingsPersistenceService>();

                            Log.Logger.Debug("Resolving MainWindowViewModel");
                            var vm = services.GetRequiredService<MainWindowViewModel>();

                            DisableAvaloniaDataAnnotationValidation();

                            Log.Logger.Debug("Creating and showing main window");
                            var mainWindow = new MainWindowView { DataContext = vm };
                            desktop.MainWindow = mainWindow;
                            mainWindow.Show();
                            splash.Close();

                            Log.Logger.Information("Startup complete");
                        }
                        catch (Exception ex)
                        {
                            Log.Logger.Fatal(ex, "Fatal error resolving services or opening main window");
                            throw;
                        }
                    });
                }
                catch (Exception ex)
                {
                    Log.Logger.Fatal(ex, "Fatal error during startup");
                    throw;
                }
            });
        }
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
                path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Audora", "logs", "audora-.log");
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
            Debug.WriteLine($"[Audora] File logging enabled → {resolvedPath}");
        }

        return logConfig.CreateLogger();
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

    private void DisableAvaloniaDataAnnotationValidation()
    {
        // Get an array of plugins to remove
        var dataValidationPluginsToRemove = BindingPlugins
            .DataValidators.OfType<DataAnnotationsValidationPlugin>().ToArray();

        // remove each entry found
        foreach (var plugin in dataValidationPluginsToRemove)
        {
            BindingPlugins.DataValidators.Remove(plugin);
        }
    }
}
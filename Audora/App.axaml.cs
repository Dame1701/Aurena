// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Audora.Infrastructure;
using Audora.Infrastructure.Services;
using Audora.Plugins;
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

            collection.AddSingleton<IConfiguration>(configuration);

            // Start hosted services
            Task.Run(async () =>
            {
                // Plugins
                using var pluginLoggerFactory = new SerilogLoggerFactory(Log.Logger);
                var pluginLogger = pluginLoggerFactory.CreateLogger("PluginManager");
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

                _services = collection.BuildServiceProvider();
                var services = _services;

                var hostedServiceDescriptors = collection
                    .Where(s => s.ServiceType == typeof(IHostedService))
                    .ToList();

                foreach (var descriptor in hostedServiceDescriptors)
                {
                    try
                    {
                        // Resolve via factory if available; fall back to a pre-built instance.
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
                                descriptor.ImplementationType?.Name ?? "unknown");
                            continue;
                        }

                        await hostedService.StartAsync(CancellationToken.None);
                        _hostedServices.Add(hostedService);
                    }
                    catch (Exception ex)
                    {
                        pluginLogger.LogError(ex, "Hosted service failed to start: {Error}", ex.Message);
                    }
                }

                Dispatcher.UIThread.Post(() =>
                {
                    // Initialise services
                    _ = services.GetService<IAlbumArtworkCacheService>();
                    _ = services.GetRequiredService<SettingsPersistenceService>();

                    var vm = services.GetRequiredService<MainWindowViewModel>();
                    DisableAvaloniaDataAnnotationValidation();

                    var mainWindow = new MainWindowView
                    {
                        DataContext = vm
                    };

                    desktop.MainWindow = mainWindow;
                    mainWindow.Show();

                    splash.Close();
                });
            });
        }
    }

    private static Serilog.Core.Logger BuildSerilogLogger(IConfiguration configuration)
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

            logConfig.WriteTo.File(path, rollingInterval: rollingInterval, retainedFileCountLimit: retainedCount);
        }

        return logConfig.CreateLogger();
    }

    private static LogEventLevel ToSerilogLevel(string melLevel) => melLevel switch
    {
        "Trace" => LogEventLevel.Verbose,
        "Information" => LogEventLevel.Information,
        "Warning" => LogEventLevel.Warning,
        "Error" => LogEventLevel.Error,
        "Critical" => LogEventLevel.Fatal,
        "None" => LogEventLevel.Fatal,
        _ => LogEventLevel.Debug
    };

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
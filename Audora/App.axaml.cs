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
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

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

        AccentColourService.ApplyAccentColor(this, Color.FromRgb(0, 150, 0));
        //AccentColourService.TryApplyPlatformAccent(this);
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

            collection.AddLogging(logging =>
            {
                logging.AddDebug();
                logging.SetMinimumLevel(LogLevel.Debug);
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
                using var pluginLoggerFactory = LoggerFactory.Create(b => b.AddDebug().SetMinimumLevel(LogLevel.Debug));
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
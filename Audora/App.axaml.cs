// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Audora.AudioEngine;
using Audora.Infrastructure;
using Audora.Infrastructure.Services;
using Audora.Plugins;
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

namespace Audora;

public class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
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
            collection.AddAudioEngineServices();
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
                    status => { dataContext!.Status = status; },
                    collection,
                    DataTemplates,
                    pluginLogger);

                var services = collection.BuildServiceProvider();

                var hostedServiceDescriptors = collection
                    .Where(s => s.ServiceType == typeof(IHostedService))
                    .ToList();

                foreach (var descriptor in hostedServiceDescriptors)
                {
                    try
                    {
                        var hostedService = (IHostedService)descriptor.ImplementationFactory!(services);
                        await hostedService.StartAsync(CancellationToken.None);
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

                    base.OnFrameworkInitializationCompleted();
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
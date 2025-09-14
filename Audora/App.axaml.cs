// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.IO;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core.Plugins;
using System.Linq;
using Audora.AudioEngine;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Audora.Infrastructure;
using Audora.Interfaces;
using Audora.Plugins;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using System.Threading;

namespace Audora;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
            .Build();
        
        var collection = new ServiceCollection();
        
        collection.AddInfrastructure();
        collection.AddServices();
        collection.AddAudioEngineServices();
        collection.AddUiServices();
        collection.AddViewModels();
        collection.AddMediaPlugins();
        
        collection.AddSingleton<IConfiguration>(configuration);
        
        // Plugins   
        PluginManager.ScanAndRegister("Plugins", collection, DataTemplates);               
        var services = collection.BuildServiceProvider();

        var hostedServiceDescriptors = collection
            .Where(s => s.ServiceType == typeof(IHostedService))
            .ToList();
    
        // Start each hosted service manually
        foreach (var factory in hostedServiceDescriptors)
        {
            var hostedService = (IHostedService)factory.ImplementationFactory!(services);
            hostedService.StartAsync(CancellationToken.None);
        }
        
        // Initialise services - must be a better way....
        _ = services.GetService<IAlbumArtworkCacheService>();
        
        var vm = services.GetRequiredService<MainWindowViewModel>();
        
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Avoid duplicate validations from both Avalonia and the CommunityToolkit. 
            // More info: https://docs.avaloniaui.net/docs/guides/development-guides/data-validation#manage-validationplugins
            DisableAvaloniaDataAnnotationValidation();
            desktop.MainWindow = new MainWindowView
            {
                DataContext = vm
            };
        }
        
        base.OnFrameworkInitializationCompleted();      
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
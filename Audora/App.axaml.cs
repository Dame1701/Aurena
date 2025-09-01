// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core.Plugins;
using System.Linq;
using Audora.AudioEngine;
using Audora.Controls;
using Audora.Core.Services;
using Audora.ViewModels;
using Audora.Views;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Audora.Infrastructure;
using Audora.Plugins;

namespace Audora;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var collection = new ServiceCollection();
        collection.AddInfrastructure();
        collection.AddServices();
        collection.AddAudioEngineServices();
        collection.AddUiServices();
        collection.AddViewModels();
        collection.AddMediaPlugins();
        
        // Plugins
        var pluginManager = new PluginManager();
        pluginManager.ScanAndRegister("Plugins", collection);
        
        //Album.Plugin.Startup.RegisterPluginServices(collection);
        
        var services = collection.BuildServiceProvider();

        // Initialise services - must be a better way....
        _ = services.GetServices<IMediaLibrary>();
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
        var dataValidationPluginsToRemove =
            BindingPlugins.DataValidators.OfType<DataAnnotationsValidationPlugin>().ToArray();

        // remove each entry found
        foreach (var plugin in dataValidationPluginsToRemove)
        {
            BindingPlugins.DataValidators.Remove(plugin);
        }
    }
}
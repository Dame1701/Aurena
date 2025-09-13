// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.IO;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core.Plugins;
using System.Linq;
using Audora.AudioEngine;
using Audora.Core.Services;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Audora.Infrastructure;
using Audora.Interfaces;
using Audora.Plugins;
using Audora.ViewModels.MediaPlugins;
using Audora.Views.MediaPlugins;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.Configuration;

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
        
        // Plugins                                                                                             
        PluginManager.ScanAndRegister("Plugins", collection);                                                  
        
        collection.AddInfrastructure();
        collection.AddServices();
        collection.AddAudioEngineServices();
        collection.AddUiServices();
        collection.AddViewModels();
        collection.AddMediaPlugins();
        
        collection.AddSingleton<IConfiguration>(configuration);
        
        var services = collection.BuildServiceProvider();
        
        // Templates                                                                        
        RegisterTemplate(typeof(PlaylistsPluginViewModel), typeof(PlaylistsPluginView));    
        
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
    
    private void RegisterTemplate(Type viewModelType, Type viewType)
    {
        var template = new FuncDataTemplate(viewModelType, (vm, scope) =>
        {
            if (Activator.CreateInstance(viewType) is not Control view)
            {
                throw new Exception($"View: {viewType.FullName} should not be null");
            }

            view.DataContext = vm;
            return view;
        });

        DataTemplates.Add(template);
    }
}
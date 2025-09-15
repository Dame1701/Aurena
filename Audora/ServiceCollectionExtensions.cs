// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Common.Editors;
using Audora.ViewModels.Common;
using Audora.ViewModels.Editors;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace Audora;

public static class ServiceCollectionExtensions
{
    public static void AddUiServices(this IServiceCollection services)
    {
        services.AddSingleton<IDispatcher>(Dispatcher.UIThread);
    }
    
    public static void AddViewModels(this IServiceCollection services)
    {
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<PlayerTransportViewModel>();
        services.AddSingleton<EditorsHostViewModel>();
        services.AddSingleton<MediaPluginsHostViewModel>();
        services.AddSingleton<TrackListViewModel>();
    }

    public static void AddMediaPlugins(this IServiceCollection services)
    {
        services.AddSingleton<AudioProcessingEditorViewModel>();
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<AudioProcessingEditorViewModel>());
        
        services.AddSingleton<MediaPoolsEditorViewModel>();
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<MediaPoolsEditorViewModel>());
        
        services.AddSingleton<SettingsEditorViewModel>();
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<SettingsEditorViewModel>());
        
        services.AddSingleton<ThemesEditorViewModel>();
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<ThemesEditorViewModel>());
    }
}
// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Remote;
using Aurena.Hosts.Scan;
using Aurena.Skins;
using Aurena.Themes;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Editors;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena;

public static class ServiceCollectionExtensions
{
    public static void AddUiServices(this IServiceCollection services)
    {
        services.AddSingleton<IDispatcher>(Dispatcher.UIThread);
        services.AddSingleton<IAccentColourService, AppAccentColourService>();
        services.AddSingleton<IAccentColourResolver, AppAccentColourResolver>();
        services.AddSingleton<ISkinService, SkinService>();
        services.AddSingleton<IThemeTransitionService, ThemeTransitionService>();
    }

    public static void AddViewModels(this IServiceCollection services)
    {
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<PlayerTransportViewModel>();
        // The mini player. Its IAssistantAgent dependency is optional (default null) — resolved only when
        // the Assistant plugin registered one, otherwise the mini player is transport-only.
        services.AddSingleton<MiniPlayerViewModel>();
        services.AddSingleton<PlaybackWarningViewModel>();
        services.AddSingleton<VuMeterViewModel>();
        services.AddSingleton<EditorsHostViewModel>();
        services.AddSingleton<MediaPluginsHostViewModel>();

        // The unified Scan tab: a host-owned MediaPluginViewModel (so it appears as a top-level tab)
        // that drives every plugin's scan through one shared directory walk.
        services.AddSingleton<MediaScanCoordinator>();
        services.AddSingleton<ScanHubViewModel>();
        services.AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<ScanHubViewModel>());
    }
}
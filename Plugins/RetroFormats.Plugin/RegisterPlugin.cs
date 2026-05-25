// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Services;
using Audora.UI;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Library;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Scan;

namespace RetroFormats.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddDbContext<RetroContext>();

        services.AddSingleton<RetroAgentRegistry>();
        services.AddSingleton<RetroScanService>();
        services.AddSingleton<RetroMediaPlayerEngineContributor>();
        services.AddSingleton<IEngineContributor>(sp => sp.GetRequiredService<RetroMediaPlayerEngineContributor>());

        services.AddSingleton<RetroScanViewModel>();
        services.AddSingleton<RetroTrackListViewModel>();
        services.AddSingleton<RetroLibraryPluginViewModel>();
        services.AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<RetroLibraryPluginViewModel>());

        services.AddSingleton<RetroMediaLibrary>();
        services.AddHostedService<RetroMediaLibrary>(sp => sp.GetRequiredService<RetroMediaLibrary>());
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(RetroLibraryPluginViewModel), typeof(RetroLibraryView));
        globalDataTemplates.RegisterTemplate(typeof(RetroScanViewModel), typeof(RetroScanView));
        globalDataTemplates.RegisterTemplate(typeof(RetroTrackListViewModel), typeof(RetroTrackListView));
    }
}
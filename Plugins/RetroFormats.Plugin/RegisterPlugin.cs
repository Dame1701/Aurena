// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.MessageBus;
using Audora.Core.Services;
using Audora.Infrastructure.Services;
using Audora.UI;
using Audora.UI.Editors;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Library;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Scan;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddSingleton<ISettingsPersistenceContributor, RetroPluginSettingsContributor>();
        services.AddSingleton<RetroFormatsSettings>(sp =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            return config.GetSection(RetroFormatsSettings.SectionName).Get<RetroFormatsSettings>() ?? new RetroFormatsSettings();
        });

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

        services.AddSingleton<RetroSettingsEditorViewModel>(sp =>
            new RetroSettingsEditorViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<RetroFormatsSettings>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<RetroSettingsEditorViewModel>());
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(RetroLibraryPluginViewModel), typeof(RetroLibraryView));
        globalDataTemplates.RegisterTemplate(typeof(RetroScanViewModel), typeof(RetroScanView));
        globalDataTemplates.RegisterTemplate(typeof(RetroTrackListViewModel), typeof(RetroTrackListView));
        globalDataTemplates.RegisterTemplate(typeof(RetroSettingsEditorViewModel), typeof(RetroSettingsEditorView));
    }
}
// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Services;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Library;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Scan;
using RetroFormats.Plugin.Search;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddPluginSettings<RetroFormatsSettings>(RetroFormatsSettings.SectionName);
        services.AddSettingsPersistence<RetroSettingsChangedEvent>(RetroFormatsSettings.SectionName, (e, s) =>
        {
            s["CiaModel"] = e.CiaModel;
            s["ClockSpeed"] = e.ClockSpeed;
            s["ClockSpeedOption"] = e.ClockSpeedOption;
            s["SidModel"] = e.SidModel;
            s["SidModelOption"] = e.SidModelOption;
            s["FilterEnabled"] = e.FilterEnabled;
            s["DigiBoostEnabled"] = e.DigiBoostEnabled;
            s["Mixer"] = e.Mixer;
            s["StereoSeparation"] = e.StereoSeparation;
            s["HvscPath"] = e.HvscPath;
            s["StilEnabled"] = e.StilEnabled;
            s["BugListEnabled"] = e.BugListEnabled;
            s["SongLengthEnabled"] = e.SongLengthEnabled;
            s["MinSubsongDurationSeconds"] = e.MinSubsongDurationSeconds;
        });

        services.AddDbContext<RetroContext>();
        services.AddScoped<RetroRepository>();
        services.AddUnitOfWork<RetroContext>();
        services.AddDatabaseMigrator<RetroContext>();

        services.AddSingleton<ITrackSource, RetroTrackSource>();

        services.AddSingleton<RetroAgentRegistry>();
        services.AddSingleton<RetroSearchService>();
        services.AddSingleton<RetroScanService>();
        services.AddSingleton<RetroMediaPlayerEngineContributor>();
        services.AddSingleton<IEngineContributor>(sp => sp.GetRequiredService<RetroMediaPlayerEngineContributor>());

        services.AddSingleton<RetroCollectionLoader>();

        services.AddSingleton<RetroTrackListViewModel>();
        services.AddSingleton<RetroSearchResultsViewModel>();
        services.AddSingleton<RetroLibraryPluginViewModel>();
        services.AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<RetroLibraryPluginViewModel>());

        services.AddSingleton<RetroMediaLibrary>();
        services.AddHostedService<RetroMediaLibrary>(sp => sp.GetRequiredService<RetroMediaLibrary>());
        services.AddSingleton<ISearchIndexRebuilder>(sp => sp.GetRequiredService<RetroMediaLibrary>());
        services.AddSingleton<IMediaScanConsumer>(sp => sp.GetRequiredService<RetroMediaLibrary>());

        services.AddSingleton<RetroSettingsEditorViewModel>(sp =>
            new RetroSettingsEditorViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<RetroFormatsSettings>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<RetroSettingsEditorViewModel>());
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(RetroLibraryPluginViewModel), typeof(RetroLibraryView));
        globalDataTemplates.RegisterTemplate(typeof(RetroTrackListViewModel), typeof(RetroTrackListView));
        globalDataTemplates.RegisterTemplate(typeof(RetroSearchResultsViewModel), typeof(RetroSearchResultsView));
        globalDataTemplates.RegisterTemplate(typeof(RetroSettingsEditorViewModel), typeof(RetroSettingsEditorView));
    }
}
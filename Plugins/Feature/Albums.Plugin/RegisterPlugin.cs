// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Artwork;
using Albums.Plugin.Badges;
using Albums.Plugin.Data;
using Albums.Plugin.Engine;
using Albums.Plugin.Events;
using Albums.Plugin.Integrations.Library;
using Albums.Plugin.LoudnessAnalysis;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Albums.Plugin.Search;
using Albums.Plugin.Tools.DurationFix;
using Albums.Plugin.Tools.MergeAlbum;
using Albums.Plugin.Tracks;
using Aurena.Extensibility;
using Aurena.Infrastructure.Services;
using Aurena.Plugins.Abstractions;
using Aurena.UI;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration, IPluginViewRegistration
{
    public void RegisterServices(IServiceCollection services)
    {
        services.AddSettingsPersistence(persistence =>
        {
            persistence.Register<AlbumSortChangedEvent>(AlbumSortPreferences.Section, (e, s) =>
            {
                s[AlbumSortPreferences.ModeKey] = e.SortMode.ToString();
                s[AlbumSortPreferences.DescendingKey] = e.SortDescending;
            });

            persistence.Register<AcoustIdSettingsChangedEvent>(AcoustIdSettings.SectionName, (e, s) =>
            {
                // The AcoustID key is a bundled application key (a shared, low-value quota key), not a
                // per-user secret, so it lives in the JSON section like the confidence threshold rather
                // than the OS credential store.
                s["ApiKey"] = e.ApiKey;
                s["MinimumConfidence"] = e.MinimumConfidence;
            });
        });

        services.AddEngineServices();
        // Declares the plugin's file-format + "Album" badges into the host's central IBadgeRegistry.
        services.AddSingleton<IBadgeCatalogContributor, AlbumBadgeContributor>();
        services.AddMetadataServices();
        services.AddDataServices();
        services.AddArtworkServices();
        services.AddTrackServices();
        services.AddAlbumServices();
        services.AddMediaScanServices();
        services.AddSearchServices();
        services.AddDurationFixServices();
        services.AddMergeAlbumServices();
        services.AddLoudnessAnalysisServices();
        services.AddLibrarySource();
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(AlbumsPluginViewModel), typeof(AlbumsPluginView));
        globalDataTemplates.RegisterTemplate(
            typeof(MediaScanSettingsViewModel), typeof(MediaScanSettingsView));
        globalDataTemplates.RegisterTemplate(typeof(TrackListViewModel), typeof(TrackListView));
    }
}
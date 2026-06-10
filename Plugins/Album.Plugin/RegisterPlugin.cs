// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Albums;
using Album.Plugin.Artwork;
using Album.Plugin.Data;
using Album.Plugin.Engine;
using Album.Plugin.Events;
using Album.Plugin.Integrations.Subsonic;
using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;
using Album.Plugin.Search;
using Album.Plugin.Tools.DurationFix;
using Album.Plugin.Tools.MergeAlbum;
using Album.Plugin.Tracks;
using Audora.Infrastructure.Services;
using Audora.UI;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddSettingsPersistence(persistence =>
        {
            persistence.Register<AlbumSortChangedEvent>("Album.Plugin", (e, s) =>
            {
                s["SortMode"] = e.SortMode;
                s["SortDescending"] = e.SortDescending;
            });

            persistence.Register<MediaScanSettingsChangedEvent>("Album.Plugin:AcoustId", (e, s) =>
            {
                s["ApiKey"] = e.ApiKey;
                s["MinimumConfidence"] = e.MinimumConfidence;
            });
        });
        services.AddEngineServices();
        services.AddMetadataServices();
        services.AddDataServices();
        services.AddArtworkServices();
        services.AddTrackServices();
        services.AddAlbumServices();
        services.AddMediaScanServices();
        services.AddSearchServices();
        services.AddDurationFixServices();
        services.AddMergeAlbumServices();
        services.AddSubsonicIntegration();
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(AlbumsPluginViewModel), typeof(AlbumsPluginView));
        globalDataTemplates.RegisterTemplate(typeof(MediaScanViewModel), typeof(MediaScanView));
        globalDataTemplates.RegisterTemplate(
            typeof(MediaScanSettingsEditorViewModel), typeof(MediaScanSettingsEditorView));
        globalDataTemplates.RegisterTemplate(typeof(TrackListViewModel), typeof(TrackListView));
        globalDataTemplates.RegisterTemplate(typeof(SearchResultsViewModel), typeof(SearchResultsView));
    }
}
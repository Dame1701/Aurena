// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Metadata;
using Audora.Core.MessageBus;
using Audora.UI;
using Audora.UI.Editors;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.MediaScan;

public static class ServiceCollectionExtensions
{
    public static void AddMediaScanServices(this IServiceCollection services)
    {
        services
            .AddSingleton<ITrackScanService, TrackScanService>()
            .AddSingleton<ITrackIdentificationService, TrackIdentificationService>()
            .AddSingleton<MediaScanViewModel>()
            .AddSingleton<AlbumTagWriter>()
            .AddSingleton<IAlbumTagWriter>(sp => sp.GetRequiredService<AlbumTagWriter>())
            .AddSingleton<ISidecarTagWriter>(sp => sp.GetRequiredService<AlbumTagWriter>())
            .AddSingleton<IMediaPoolService, MediaPoolService>();

        services.AddSingleton<MediaScanSettingsEditorViewModel>(sp =>
            new MediaScanSettingsEditorViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<AcoustIdSettings>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<MediaScanSettingsEditorViewModel>());
    }
}
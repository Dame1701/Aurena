// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Metadata;
using Aurena.Core.MessageBus;
using Aurena.UI.Editors;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.MediaScan;

internal static class ServiceCollectionExtensions
{
    public static void AddMediaScanServices(this IServiceCollection services)
    {
        services
            .AddSingleton<ITrackScanService, TrackScanService>()
            .AddSingleton<ITrackIdentificationService, TrackIdentificationService>()
            .AddSingleton<MediaScanViewModel>()
            .AddSingleton<AlbumTagWriter>()
            .AddSingleton<IAlbumTagWriter>(sp => sp.GetRequiredService<AlbumTagWriter>())
            .AddSingleton<ISidecarTagWriter>(sp => sp.GetRequiredService<AlbumTagWriter>());

        services.AddSingleton<MediaScanSettingsViewModel>(sp =>
            new MediaScanSettingsViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<AcoustIdSettings>()));
        services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<MediaScanSettingsViewModel>());
    }
}
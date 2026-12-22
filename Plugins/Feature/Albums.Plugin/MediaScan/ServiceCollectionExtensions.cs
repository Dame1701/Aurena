// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Aurena.Core.MessageBus;
using Aurena.UI.Editors;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.MediaScan;

internal static class ServiceCollectionExtensions
{
    public static void AddMediaScanServices(this IServiceCollection services)
    {
        services
            .AddSingleton<ITrackScanService, TrackScanService>()
            .AddSingleton<ITrackIdentifier, TrackIdentifier>()
            .AddSingleton<ISidecarTagWriter, AlbumTagWriter>();

        services.AddSingleton<MediaScanSettingsViewModel>(sp =>
            new MediaScanSettingsViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<AcoustIdSettings>()));
        services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<MediaScanSettingsViewModel>());
    }
}
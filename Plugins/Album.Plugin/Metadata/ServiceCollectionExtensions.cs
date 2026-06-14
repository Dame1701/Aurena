// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Services.RateLimiting;
using Aurena.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Metadata;

internal static class ServiceCollectionExtensions
{
    public static void AddMetadataServices(this IServiceCollection services)
    {
        services.AddPluginSettings<AcoustIdSettings>(AcoustIdSettings.SectionName);
        services.AddPluginSettings<FingerprintingSettings>(FingerprintingSettings.SectionName);

        // Per-host request pacing shared across every caller (metadata + artwork) hitting these APIs.
        services.AddRateLimiter(WellKnownRateLimits.MusicBrainz);
        services.AddRateLimiter(WellKnownRateLimits.AcoustId);
        services.AddRateLimiter(WellKnownRateLimits.ITunes);
        services.AddRateLimiter(WellKnownRateLimits.Deezer);
        services.AddRateLimiter(WellKnownRateLimits.CoverArtArchive);

        services.AddSingleton<IFpcalcService, FpcalcService>();
        services.AddSingleton<IAcoustIdClient, AcoustIdClient>();
        services.AddSingleton<IMusicBrainzClient, MusicBrainzClient>();
        services.AddSingleton<ISidecarService, SidecarService>();
        services.AddSingleton<IMetadataManagementService, MetadataManagementService>();

        services.AddHttpClient("AcoustID");
        services.AddHttpClient("MusicBrainz", client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Aurena/1.0 ( https://github.com/AurenaMusic/Aurena )");
        });
    }
}
// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata.TrueAudio;
using Aurena.Core.Services.RateLimiting;
using Aurena.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Metadata;

internal static class ServiceCollectionExtensions
{
    public static void AddMetadataServices(this IServiceCollection services)
    {
        // Not a service: TagLib's type table is process-wide static state, and this is the plugin's one
        // startup hook that runs before anything reads a tag. Everything that touches metadata — the scan,
        // the tag writer, the sidecar path — goes through TagLib.File.Create, so this single call is what
        // makes .tta readable to all of them. Idempotent, because tests register it too.
        TrueAudioTagSupport.Ensure();

        // The AcoustID key is a bundled application key read straight from the JSON section — no secret
        // store override (it is not a per-user secret).
        services.AddPluginSettings<AcoustIdSettings>(AcoustIdSettings.SectionName);
        services.AddPluginSettings<FingerprintingSettings>(FingerprintingSettings.SectionName);

        // Per-host request pacing shared across every caller (metadata + artwork) hitting these APIs. MusicBrainz
        // is shared with artwork; the artwork-only hosts are registered by the artwork services.
        services.AddRateLimiter(WellKnownRateLimits.MusicBrainz);
        services.AddRateLimiter(WellKnownRateLimits.AcoustId);

        services.AddSingleton<IFpcalcService, FpcalcService>();
        services.AddSingleton<IAcoustIdClient, AcoustIdClient>();
        services.AddSingleton<IMusicBrainzClient, MusicBrainzClient>();
        services.AddSingleton<ITagReader, TagLibTagReader>();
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
// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Metadata;

public static class ServiceCollectionExtensions
{
    public static void AddMetadataServices(this IServiceCollection services)
    {
        services.AddSingleton<AcoustIdSettings>(sp =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            return config.GetSection(AcoustIdSettings.SectionName).Get<AcoustIdSettings>() ?? new AcoustIdSettings();
        });

        services.AddSingleton<IFpcalcService, FpcalcService>();
        services.AddSingleton<IAcoustIdClient, AcoustIdClient>();
        services.AddSingleton<IMusicBrainzClient, MusicBrainzClient>();
        services.AddSingleton<ISidecarService, SidecarService>();
        services.AddSingleton<IMetadataManagementService, MetadataManagementService>();
        
        services.AddHttpClient("AcoustID");
        services.AddHttpClient("MusicBrainz", client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Audora/1.0 ( https://github.com/AudoraMusic/Audora )");
        });
    }
}
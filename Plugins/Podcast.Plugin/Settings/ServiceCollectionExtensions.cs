// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Settings;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPodcastSettings(this IServiceCollection services)
    {
        return services.AddSingleton<PodcastSettings>(sp =>
        {
            var configuration = sp.GetRequiredService<IConfiguration>();
            return configuration.GetSection(PodcastSettings.SectionName).Get<PodcastSettings>() ?? new PodcastSettings();
        });
    }
}

// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Infrastructure.Services;
using Aurena.UI.Editors;
using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Settings;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPodcastSettings(this IServiceCollection services)
    {
        return services
            .AddPluginSettings<PodcastSettings>(PodcastSettings.SectionName)
            .AddSettingsPersistence<PodcastSettingsChangedEvent>(PodcastSettings.SectionName, (e, s) =>
            {
                s["ApiKey"] = e.ApiKey;
                s["ApiSecret"] = e.ApiSecret;
                s["RefreshIntervalMinutes"] = e.RefreshIntervalMinutes;
                s["DefaultMediaPoolId"] = e.DefaultMediaPoolId;
                s["AutoDownload"] = e.AutoDownload;
            })
            .AddSingleton<PodcastSettingsEditorViewModel>()
            .AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<PodcastSettingsEditorViewModel>());
    }
}
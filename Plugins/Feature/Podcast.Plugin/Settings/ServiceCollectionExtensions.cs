// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Security;
using Aurena.Infrastructure.Services;
using Aurena.UI.Editors;
using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Settings;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPodcastSettings(this IServiceCollection services)
    {
        return services
            .AddPluginSettings<PodcastSettings>(PodcastSettings.SectionName, (s, store) =>
            {
                s.ApiKey = store.Get(PodcastSecretKeys.ApiKey) ?? s.ApiKey;
                s.ApiSecret = store.Get(PodcastSecretKeys.ApiSecret) ?? s.ApiSecret;
            })
            .AddSettingsPersistence<PodcastSettingsChangedEvent>(PodcastSettings.SectionName, (e, s) =>
            {
                // ApiKey/ApiSecret are secrets → OS credential store (AddSecretPersistence below), not JSON.
                s["RefreshIntervalMinutes"] = e.RefreshIntervalMinutes;
                s["DefaultMediaPoolId"] = e.DefaultMediaPoolId;
                s["AutoDownload"] = e.AutoDownload;
            })
            .AddSecretPersistence<PodcastSettingsChangedEvent>(e =>
                [(PodcastSecretKeys.ApiKey, e.ApiKey), (PodcastSecretKeys.ApiSecret, e.ApiSecret)])
            .AddSingleton<PodcastSettingsEditorViewModel>()
            .AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<PodcastSettingsEditorViewModel>());
    }
}
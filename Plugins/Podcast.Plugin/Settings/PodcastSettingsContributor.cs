// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Infrastructure.Services;

namespace Podcast.Plugin.Settings;

public sealed class PodcastSettingsContributor : ISettingsPersistenceContributor
{
    public void Configure(ISettingsPersistenceService persistence)
    {
        persistence.Register<PodcastSettingsChangedEvent>(PodcastSettings.SectionName, (e, s) =>
        {
            s["ApiKey"] = e.ApiKey;
            s["ApiSecret"] = e.ApiSecret;
            s["RefreshIntervalMinutes"] = e.RefreshIntervalMinutes;
            s["DefaultMediaPoolId"] = e.DefaultMediaPoolId;
            s["AutoDownload"] = e.AutoDownload;
        });
    }
}

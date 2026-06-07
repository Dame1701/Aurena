// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Podcast.Plugin.Settings;

public class PodcastSettings
{
    public const string SectionName = "Podcast.Plugin";

    public string ApiKey { get; set; } = string.Empty;

    public string ApiSecret { get; set; } = string.Empty;

    public int RefreshIntervalMinutes { get; set; } = 60;

    public string DownloadDirectory { get; set; } = string.Empty;

    public bool AutoDownload { get; set; }

    public bool HasPodcastIndexCredentials =>
        !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ApiSecret);
}

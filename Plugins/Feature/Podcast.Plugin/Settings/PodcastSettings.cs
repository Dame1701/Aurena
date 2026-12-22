// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Podcast.Plugin.Settings;

internal class PodcastSettings
{
    public const string SectionName = "Podcast.Plugin";

    public string ApiKey { get; set; } = string.Empty;

    public string ApiSecret { get; set; } = string.Empty;

    public int RefreshIntervalMinutes { get; set; } = 60;

    // The media pool new subscriptions download into, stored as MediaPoolId.ToString().
    // Empty = none chosen (subscribe falls back to the app default pool, then the first pool).
    public string DefaultMediaPoolId { get; set; } = string.Empty;

    public bool AutoDownload { get; set; }

    public bool HasPodcastIndexCredentials =>
        !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ApiSecret);

    public MediaPoolId? DefaultPoolId =>
        MediaPoolId.TryParse(DefaultMediaPoolId, out var id) && id != MediaPoolId.Empty ? id : null;
}
// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace Podcast.Plugin.Settings;

internal sealed record PodcastSettingsChangedEvent(
    string ApiKey,
    string ApiSecret,
    int RefreshIntervalMinutes,
    string DefaultMediaPoolId,
    bool AutoDownload) : AppEvent, IDomainEvent;
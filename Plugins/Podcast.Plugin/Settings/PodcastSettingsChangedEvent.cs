// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using MessagePack;

namespace Podcast.Plugin.Settings;

[MessagePackObject(true)]
public sealed record PodcastSettingsChangedEvent(
    string ApiKey,
    string ApiSecret,
    int RefreshIntervalMinutes,
    string DefaultMediaPoolId,
    bool AutoDownload) : AppEvent;

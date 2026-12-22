// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Podcast.Plugin.Settings;

internal sealed record PodcastSettingsChangedEvent(
    string ApiKey,
    string ApiSecret,
    int RefreshIntervalMinutes,
    string DefaultMediaPoolId,
    bool AutoDownload) : AppEvent, IDomainEvent;
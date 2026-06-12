// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;

namespace Podcast.Plugin.Events;

internal sealed record RefreshPodcastsRequestedEvent : AppEvent;

internal sealed record PodcastLibraryUpdatedEvent : AppEvent;

internal sealed record PodcastRefreshStartedEvent(int Total) : AppEvent;

internal sealed record PodcastRefreshProgressEvent(string FeedTitle, int Current, int Total) : AppEvent;

internal sealed record PodcastRefreshCompletedEvent : AppEvent;
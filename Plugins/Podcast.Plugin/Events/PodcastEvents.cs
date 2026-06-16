// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace Podcast.Plugin.Events;

internal sealed record RefreshPodcastsRequestedEvent : AppEvent, IDomainEvent, IAppCommand;

internal sealed record PodcastLibraryUpdatedEvent : AppEvent, IDomainEvent;

internal sealed record PodcastRefreshStartedEvent(int Total) : AppEvent, IDomainEvent;

internal sealed record PodcastRefreshProgressEvent(string FeedTitle, int Current, int Total) : AppEvent, IDomainEvent;

internal sealed record PodcastRefreshCompletedEvent : AppEvent, IDomainEvent;
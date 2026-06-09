// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using MessagePack;

namespace Podcast.Plugin.Events;

[MessagePackObject(true)]
public sealed record RefreshPodcastsRequestedEvent : AppEvent;

[MessagePackObject(true)]
public sealed record PodcastLibraryUpdatedEvent : AppEvent;

[MessagePackObject(true)]
public sealed record PodcastRefreshStartedEvent(int Total) : AppEvent;

[MessagePackObject(true)]
public sealed record PodcastRefreshProgressEvent(string FeedTitle, int Current, int Total) : AppEvent;

[MessagePackObject(true)]
public sealed record PodcastRefreshCompletedEvent : AppEvent;

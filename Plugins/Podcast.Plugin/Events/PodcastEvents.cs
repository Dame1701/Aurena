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

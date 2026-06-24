// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace Podcast.Plugin.Events;

internal sealed record RefreshPodcastsRequestedEvent : AppEvent, IDomainEvent, IAppCommand;

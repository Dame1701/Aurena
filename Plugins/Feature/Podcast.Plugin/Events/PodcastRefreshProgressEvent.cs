// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Podcast.Plugin.Events;

internal sealed record PodcastRefreshProgressEvent(string FeedTitle, int Current, int Total) : AppEvent, IDomainEvent;
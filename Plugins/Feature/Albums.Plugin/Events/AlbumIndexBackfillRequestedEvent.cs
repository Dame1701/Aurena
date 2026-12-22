// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Albums.Plugin.Events;

// Published by AlbumTrackIndexer to itself at StartAsync to run the one-time index backfill on its own
// serial queue, alongside the upsert/remove/reconcile handlers. Those handlers and the backfill both
// mutate the same ITrackIndex, so the backfill must ride the lane rather than run fire-and-forget (a
// `_ = Task.Run(...)` could interleave with a handler — e.g. re-add tracks a concurrent removal just
// deleted). Mirrors AudioPlayService's PreloadNextRequestedEvent. See docs/message-bus.md.
internal sealed record AlbumIndexBackfillRequestedEvent : AppEvent, IDomainEvent, IAppCommand;
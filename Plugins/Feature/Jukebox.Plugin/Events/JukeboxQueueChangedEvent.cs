// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Jukebox.Plugin.Jukebox;

namespace Jukebox.Plugin.Events;

// Published whenever the jukebox queue/now-playing changes. Consumed only within this plugin (the tab
// view-model, and — when the remote server is present — the plugin's own SSE relay), so it is a domain
// event; the remote server no longer knows about it.
internal sealed record JukeboxQueueChangedEvent(JukeboxState State) : AppEvent, IDomainEvent;
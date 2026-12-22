// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

public sealed record MediaBrowserTrackCollectionChangedEvent(
    TrackCollectionSnapshot? TrackCollection,
    TrackId? InitialTrackId = null) : AppEvent, IIntegrationEvent;
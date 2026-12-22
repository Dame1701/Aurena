// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.Events;

/// <summary>
///     Requests the media host switch its browser view. <paramref name="Collection" /> is set only
///     for remote-control browse events; the host uses it to gate navigation so a remote action
///     only switches the desktop into a collection's Tracks view when the selected plugin owns that
///     collection (i.e. the matching tab is open). In-app navigation leaves it null.
/// </summary>
public record MediaBrowserViewChangedEvent(MediaBrowserViewType ViewType, TrackCollectionSnapshot? Collection = null)
    : AppEvent, IIntegrationEvent;
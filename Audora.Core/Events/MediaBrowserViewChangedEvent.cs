// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using MessagePack;

namespace Audora.Core.Events;

/// <summary>
///     Requests the media host switch its browser view. <paramref name="Collection" /> is set only
///     for remote-control browse events; the host uses it to gate navigation so a remote action
///     only switches the desktop into a collection's Tracks view when the selected plugin owns that
///     collection (i.e. the matching tab is open). In-app navigation leaves it null.
/// </summary>
[MessagePackObject(true)]
public record MediaBrowserViewChangedEvent(MediaBrowserViewType ViewType, TrackCollection? Collection = null)
    : AppEvent;
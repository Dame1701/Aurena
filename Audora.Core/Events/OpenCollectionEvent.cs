// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.TypedIds;
using MessagePack;

namespace Audora.Core.Events;

/// <summary>
///     Requests the media host open a collection in its detail (Tracks) view. This is a single
///     orchestrated navigation: the host loads the collection into the owning plugin's detail
///     view-model and switches the view in one sequenced step, so the detail is never shown still
///     holding the previously-opened collection.
///     <para>
///         <paramref name="PluginName" /> is null for in-app opens (the owning tab is already
///         selected) and set when the host must switch tabs first (transport "back to playing",
///         remote browse).
///     </para>
/// </summary>
[MessagePackObject(true)]
public sealed record OpenCollectionEvent(
    TrackCollection Collection,
    TrackId? FocusTrackId = null,
    string? PluginName = null) : AppEvent;

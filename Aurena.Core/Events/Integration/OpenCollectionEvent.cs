// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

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
///     <para>
///         Carries an immutable <see cref="TrackCollectionSnapshot" /> (never a live aggregate) — the
///         host re-hydrates the owning plugin's native collection from its track store before opening.
///         A plugin without a store (Playlists) consumes the snapshot directly, so its publishers pass
///         the richer subtype (PlaylistSnapshot).
///     </para>
/// </summary>
public sealed record OpenCollectionEvent(
    TrackCollectionSnapshot Collection,
    TrackId? FocusTrackId = null,
    string? PluginName = null) : AppEvent, IIntegrationEvent, IAppCommand;
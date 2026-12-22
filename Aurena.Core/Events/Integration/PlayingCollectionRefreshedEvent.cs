// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.Events;

/// <summary>
///     Re-publishes the <i>contents</i> of the collection already playing, when its track set changes in
///     place but its identity does not — e.g. the retro min-subsong-duration filter is changed, dropping
///     or restoring subsongs. The audio service adopts the new snapshot for the same collection id without
///     reloading the current track, so the currently playing track keeps going while shuffle / sequential
///     advancement draws from the refreshed set.
///     <para>
///         Distinct from <see cref="MediaEngineTrackChangedEvent" />, which <i>starts</i> playback at an
///         index (and which play-history / the SSE relay treat as a new play). A refresh is neither a new
///         play nor a seek.
///     </para>
///     <para>
///         The payload is a deeply immutable <see cref="TrackCollectionSnapshot" />. Publish it via
///         <see cref="MessageBus.PlaybackPublishExtensions.PublishCollectionRefresh" />, which performs the freeze.
///     </para>
/// </summary>
public sealed record PlayingCollectionRefreshedEvent(TrackCollectionSnapshot Collection)
    : AppEvent, IIntegrationEvent;
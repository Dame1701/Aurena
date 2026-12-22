// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Models;

namespace Aurena.Core.Playback;

/// <summary>
///     A read-only snapshot of "where playback is" handed to an <see cref="ITrackNavigator" /> so it can
///     decide the track around the current one. <see cref="OrderedTracks" /> is the playing collection's
///     frozen track list; <see cref="CurrentIndex" /> is the position of the track playing now.
///     <para>
///         The built-in navigators (Linear / Shuffle / Repeat) use the cursor to compute their neighbour;
///         a navigator that owns its own queue (the Jukebox) ignores it. The navigator never reaches back
///         into the audio service — everything it needs to answer a peek is on the cursor.
///     </para>
///     <para>
///         <see cref="Collection" /> is the (immutable) collection <see cref="OrderedTracks" /> belongs to,
///         when one is playing. The neighbour-computing navigators never need it — <see cref="OrderedTracks" />
///         and <see cref="CurrentIndex" /> are enough — so it is optional and defaults to <c>null</c>. The play
///         queue uses it to freeze the collection identity of the context it must resume to after it drains, so
///         the resumed selection can carry that collection and switch back to it gaplessly.
///     </para>
/// </summary>
public readonly record struct PlaybackCursor(
    IReadOnlyList<ITrack> OrderedTracks,
    int CurrentIndex,
    TrackCollection? Collection = null);
// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;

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
/// </summary>
public readonly record struct PlaybackCursor(IReadOnlyList<ITrack> OrderedTracks, int CurrentIndex);

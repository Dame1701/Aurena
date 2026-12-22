// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.Playback;

/// <summary>
///     One strategy for "what track plays around the current one." A single abstraction over the three
///     things that used to compute this separately inside <c>AudioPlayService</c>: the play-mode switch
///     (Linear / Shuffle / Repeat), the manual next/previous skip, and the Jukebox's queue override.
///     <para>
///         Peeks are non-consuming — they drive gapless preload (and the "is previous available?" check),
///         so the engine can look one step ahead without moving the cursor. A move is only realised when the
///         audio service commits it and calls back <see cref="OnAdvanced" /> / <see cref="OnMovedBack" />;
///         that split is what lets a stateful navigator (Shuffle's played-history, the Jukebox queue) carry
///         its position forward rather than reconstruct it from the track afterwards.
///     </para>
///     Public because the Jukebox plugin implements it out-of-assembly; the built-in navigators are internal
///     to <c>Aurena.Audio</c>.
/// </summary>
public interface ITrackNavigator
{
    /// <summary>
    ///     The track that would play after the current one, together with the position it was chosen at
    ///     (see <see cref="NextTrackSelection" />) so a duplicate track id stays disambiguated. Does not
    ///     consume. <c>null</c> when there is nothing to play forward (e.g. a forward-only queue run dry).
    /// </summary>
    NextTrackSelection? PeekNext(PlaybackCursor cursor);

    /// <summary>
    ///     The track that would play before the current one (Shuffle walks back the actually-heard order).
    ///     Does not consume. <c>null</c> when there is nothing behind the cursor (e.g. a forward-only queue,
    ///     or Shuffle with no history yet) — the transport uses this to gate the previous button.
    /// </summary>
    NextTrackSelection? PeekPrevious(PlaybackCursor cursor);

    /// <summary>
    ///     Whether a previous track is available right now — a <em>pure, non-mutating</em> query, so the
    ///     transport can call it off the playback lane to gate its previous button without the side effects
    ///     <see cref="PeekPrevious" /> may have (re-anchoring on an external jump). May be momentarily stale
    ///     across a transition; the transport re-queries on the next track change.
    /// </summary>
    bool HasPrevious(PlaybackCursor cursor);

    /// <summary>
    ///     The audio service committed the forward move a prior <see cref="PeekNext" /> proposed. Stateful
    ///     navigators advance their position / consume their queue here.
    /// </summary>
    void OnAdvanced(PlaybackCursor cursor);

    /// <summary>
    ///     The audio service committed the backward move a prior <see cref="PeekPrevious" /> proposed.
    ///     Stateful navigators walk their position back here.
    /// </summary>
    void OnMovedBack(PlaybackCursor cursor);

    /// <summary>
    ///     The playing collection changed or was refreshed in place — drop any collection-scoped state
    ///     (Shuffle's order + history) and regenerate against the new set.
    /// </summary>
    void OnCollectionChanged(PlaybackCursor cursor);
}
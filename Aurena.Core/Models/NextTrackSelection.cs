// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;

namespace Aurena.Core.Models;

/// <summary>
///     The next track to play together with <em>the position it was chosen at</em>. Producers of the next
///     track — the built-in play-mode logic and any external <c>NextTrackProvider</c> (the jukebox) — know
///     the index at the moment they pick the track, so they carry it here rather than have the audio service
///     reconstruct it from the track later. Reconstruction by id is ambiguous when a collection holds the
///     same track id more than once (a playlist with the same song twice); carrying the index removes the
///     ambiguity by making the position, not the track, the identity of the slot being advanced to.
///     <para>
///         <see cref="Index" /> is the position of <see cref="Track" /> within the collection that will be
///         playing. A provider whose track lives in a different collection than the one currently playing
///         still supplies it; the audio service range-guards it before adopting it.
///     </para>
/// </summary>
public readonly record struct NextTrackSelection(ITrack Track, int Index);

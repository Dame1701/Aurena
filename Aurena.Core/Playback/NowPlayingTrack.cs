// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Playback;

/// <summary>
///     What the OS needs to draw a now-playing card: the descriptive facts, by value.
///     <para>
///         Built by the coordinator from the <see cref="Models.TrackCollectionSnapshot" /> a
///         <see cref="Events.TrackChangedEvent" /> carries, so a back-end is never handed a live aggregate to
///         read on an OS callback thread. Every field is already a string / value type — nothing here needs
///         re-resolving, which matters because two of the three platforms want this marshalled onto their own
///         main thread.
///     </para>
/// </summary>
/// <param name="Id">
///     The track's own id. Carried because MPRIS wants a stable per-track object path, and because a
///     back-end that is asked to update a card needs to know whether it is the same track.
/// </param>
/// <param name="Title">The track's name.</param>
/// <param name="CollectionName">The album / playlist / feed it is playing from, or empty.</param>
/// <param name="Artist">
///     The performing artist where the source hydrates one (<see cref="Abstractions.IDescribedTrack" />),
///     otherwise the collection's own attribution — which for an album is the album artist. Empty when
///     neither is known (a retro module).
/// </param>
/// <param name="TrackNumber">Its 1-based position within the collection, or 0 when the source has no numbering.</param>
/// <param name="Duration">Its full, real duration. <see cref="TimeSpan.Zero" /> when unknown.</param>
/// <param name="ArtworkPath">
///     A path to the cover image on disk, or null. All three OS APIs take a file, so no decoding happens
///     here — but a back-end must do its own decoding off the UI thread.
/// </param>
public sealed record NowPlayingTrack(
    TrackId Id,
    string Title,
    string CollectionName,
    string Artist,
    int TrackNumber,
    TimeSpan Duration,
    string? ArtworkPath);

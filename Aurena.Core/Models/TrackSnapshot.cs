// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Models;

/// <summary>
///     A deeply-immutable, by-value freeze of a single <see cref="ITrack" />, carried on the elements of a
///     <see cref="TrackCollectionSnapshot" />. Every member is copied by value at <see cref="From" />, so a
///     later in-place mutation of the live track (a title trim, a re-rate) can never leak through a snapshot
///     that already froze it — the snapshot holds an independent copy, not a shared reference. This is what
///     makes the snapshot convention <i>element</i>-immutable and not merely aggregate-immutable.
///     <para>
///         It implements every track-capability interface a live track can advertise
///         (<see cref="IFileTrack" />, <see cref="IRatableTrack" />, <see cref="IDescribedTrack" />), so any
///         polymorphic <c>as IFileTrack</c> / <c>as IDescribedTrack</c> read that worked on the live track
///         keeps working on the snapshot — capability completeness is structural, established once here. A
///         consumer that genuinely needs the live entity (sidecar / fingerprint editing, rating write-back)
///         re-hydrates it by <see cref="ITrack.Id" />; it never reconstructs the entity from this frozen copy.
///     </para>
///     <para>
///         Internal by design: the concrete type is never named across an assembly boundary. Plugins consume
///         a snapshot's tracks through the read-only <see cref="ITrack" /> surface (and downcast to the public
///         capability interfaces), and richer collection snapshots such as <c>AlbumSnapshot</c> reuse the base
///         <see cref="TrackCollectionSnapshot" /> copy-ctor, which is the single sanctioned live→value seam.
///     </para>
/// </summary>
internal sealed record TrackSnapshot : IFileTrack, IRatableTrack, IDescribedTrack
{
    private TrackSnapshot(ITrack source)
    {
        Id = source.Id;
        SourceId = source.SourceId;
        Name = source.Name;
        Index = source.Index;
        DiscNumber = source.DiscNumber;
        Duration = source.Duration;
        FilePath = source.FilePath;
        SubsongIndex = source.SubsongIndex;
        MediaPoolId = (source as IFileTrack)?.MediaPoolId ?? default;
        Rating = (source as IRatableTrack)?.Rating ?? 0;
        AlbumName = (source as IDescribedTrack)?.AlbumName ?? string.Empty;
        ArtistName = (source as IDescribedTrack)?.ArtistName ?? string.Empty;
    }

    public int Rating { get; }

    public string AlbumName { get; }

    public string ArtistName { get; }

    public TrackId Id { get; }

    public SourceId SourceId { get; }

    public string Name { get; }

    public int Index { get; }

    public int DiscNumber { get; }

    public TimeSpan Duration { get; }

    public string FilePath { get; }

    public int SubsongIndex { get; }

    public MediaPoolId MediaPoolId { get; }

    // IRatableTrack exposes a settable Rating so the rating service can write the hydrated value back onto a
    // LIVE track. A snapshot is frozen, so the value is carried by-value (above) and the interface setter is a
    // guard, not a mutation point — a consumer that wants to change a rating rates the live track by id.
    int IRatableTrack.Rating
    {
        get => Rating;
        set => throw new NotSupportedException(
            "TrackSnapshot is immutable; rate the live track (by id) via IRatingService instead.");
    }

    /// <summary>
    ///     Freezes <paramref name="source" /> into a by-value snapshot. Idempotent: an already-frozen
    ///     <see cref="TrackSnapshot" /> is returned as-is rather than re-copied.
    /// </summary>
    public static TrackSnapshot From(ITrack source) => source as TrackSnapshot ?? new TrackSnapshot(source);
}
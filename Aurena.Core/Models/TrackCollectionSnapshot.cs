// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Aurena.Core.Abstractions;

namespace Aurena.Core.Models;

/// <summary>
///     An immutable, frozen view of a <see cref="TrackCollection" /> for the play boundary. Built once
///     from whatever provider produced the playing collection (album, playlist, retro module, podcast
///     feed, …) and never mutated, so it is safe to share — over time and across threads — between the
///     audio service, the transport UI and remote subscribers.
///     <para>
///         It implements every collection capability interface and copies whichever the source advertised,
///         so any polymorphic <c>as IGenredCollection</c> / <c>as IAttributedCollection</c> read that
///         worked on the live aggregate keeps working on the snapshot — capability completeness is
///         structural, not a per-call-site checklist.
///     </para>
/// </summary>
public class TrackCollectionSnapshot
    : TrackCollection, IGenredCollection, IArtworkCollection, IReleasedCollection
{
    // Protected so a plugin can extend the frozen view with its own management facts (e.g.
    // PlaylistSnapshot adds IsSmart/Version/SmartRules) while reusing this capability-copying ctor.
    // The base freeze stays the single place capability completeness is established.
    protected TrackCollectionSnapshot(TrackCollection source)
    {
        CollectionId = source.CollectionId;
        Name = source.Name;
        // A frozen copy of the track list. The elements are shared ITrack references (the interface is
        // read-only), but the list never reallocates on read — which is why the playing collection no
        // longer needs a per-instance OrderedTracks cache.
        OrderedTracks = [.. source.OrderedTracks];
        SourcePluginName = source.SourcePluginName;
        Genres = source is IGenredCollection g ? ImmutableArray.CreateRange(g.Genres) : ImmutableArray<string>.Empty;
        ArtworkPath = (source as IArtworkCollection)?.ArtworkPath;
        Artist = (source as IAttributedCollection)?.Artist ?? string.Empty;
        Year = (source as IReleasedCollection)?.Year ?? 0;
    }

    public override string SourcePluginName { get; }

    public string? ArtworkPath { get; }

    public IReadOnlyList<string> Genres { get; }

    public string Artist { get; }

    public uint Year { get; }

    /// <summary>
    ///     Freezes <paramref name="source" /> into a snapshot. Idempotent: an already-frozen snapshot is
    ///     returned as-is rather than re-copied (e.g. when the audio service re-publishes the playing
    ///     collection on skip).
    /// </summary>
    public static TrackCollectionSnapshot From(TrackCollection source)
        => source as TrackCollectionSnapshot ?? new TrackCollectionSnapshot(source);
}
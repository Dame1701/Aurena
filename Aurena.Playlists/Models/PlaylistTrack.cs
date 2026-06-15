// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel.DataAnnotations.Schema;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using MessagePack;

namespace Aurena.Playlists.Models;

[MessagePackObject(true)]
public sealed class PlaylistTrack
{
    private PlaylistRowTrack? _rowTrack;

    public PlaylistTrack(string sourceId, string trackId)
    {
        Id = PlaylistTrackId.Generate();
        SourceId = sourceId;
        TrackId = trackId;
    }

    // Required for EF Core
#pragma warning disable CS8618
    private PlaylistTrack()
    {
    }
#pragma warning restore CS8618

    public PlaylistTrackId Id { get; init; }

    public string SourceId { get; init; }

    public string TrackId { get; init; }

    public int Index { get; set; }

    // Denormalised display facts, stored on the row so the list/editor/remote render without resolving the
    // track against its owning plugin. Written when the track is added (from the resolved track) and kept
    // fresh by PlaylistMediaLibrary on album-rename. FilePath is deliberately NOT stored — it is resolved
    // lazily at playback (see RowTrack).
    public string Name { get; set; } = string.Empty;

    public string ArtistName { get; set; } = string.Empty;

    public string AlbumName { get; set; } = string.Empty;

    public long DurationTicks { get; set; }

    // The track's number on its own album (the "(7)" in a "3 (7)" row label); 0 when unknown.
    public int TrackNumber { get; set; }

    // The playable/display view of this row: display straight from the columns above, with FilePath filled
    // in lazily at the load/preroll boundary when the playlist is about to play
    // (AudioPlayService.EnsurePlayableAsync). One stable instance per row, so a resolved FilePath sticks
    // across OrderedTracks reads. Transient.
    [NotMapped] [IgnoreMember] public PlaylistRowTrack RowTrack => _rowTrack ??= new PlaylistRowTrack(this);

    // Builds a row from a freshly resolved track, capturing its display facts and its already-known
    // FilePath so a just-added track is immediately playable.
    public static PlaylistTrack Describing(ITrack track)
    {
        var row = new PlaylistTrack(track.SourceId, track.Id.ToString());
        row.ApplyDisplay(track);
        return row;
    }

    // Copies the display facts (and known FilePath) off a resolved track onto this row. Used when adding a
    // track and when back-filling rows that pre-date the denormalised columns.
    public void ApplyDisplay(ITrack track)
    {
        Name = track.Name;
        ArtistName = (track as IDescribedTrack)?.ArtistName ?? string.Empty;
        AlbumName = (track as IDescribedTrack)?.AlbumName ?? string.Empty;
        DurationTicks = track.Duration.Ticks;
        TrackNumber = track.Index;
        RowTrack.FilePath = track.FilePath;
    }

    // A fresh copy of this row (new identity, same keys + display facts), for duplicating a playlist.
    public PlaylistTrack CloneRow()
    {
        return CopyWith(PlaylistTrackId.Generate());
    }

    // A persistence copy that keeps this row's identity and all its fields — used by the repository when
    // rebuilding the tracked collection so the denormalised display columns survive a save.
    public PlaylistTrack CopyPersistent()
    {
        return CopyWith(Id);
    }

    private PlaylistTrack CopyWith(PlaylistTrackId id)
    {
        return new PlaylistTrack(SourceId, TrackId)
        {
            Id = id,
            Index = Index,
            Name = Name,
            ArtistName = ArtistName,
            AlbumName = AlbumName,
            DurationTicks = DurationTicks,
            TrackNumber = TrackNumber
        };
    }
}
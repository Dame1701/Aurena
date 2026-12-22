// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel.DataAnnotations.Schema;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;

namespace Playlists.Plugin.Data.Models;

public sealed class PlaylistTrack
{

    public PlaylistTrack(SourceId sourceId, string trackId)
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

    public SourceId SourceId { get; init; }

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

    // Absolute path of the linked file, and null for every ordinary row. Set only on an imported-playlist
    // row: those link straight to a file on disk (they have no owning pool/source to resolve against), so
    // they are the one case that stores its own path. ImportedTrackSource reads this to make the row
    // playable — see AudioPlayService.EnsurePlayableAsync.
    // ReSharper disable once EntityFramework.ModelValidation.UnlimitedStringLength
    public string? LinkedFilePath { get; set; }

    // The playable/display view of this row: display straight from the columns above. Its FilePath is
    // always empty, so playback resolves the path lazily through the owning source at the load/preroll
    // boundary (AudioPlayService.EnsurePlayableAsync). One stable instance per row. Transient.
    [NotMapped] public PlaylistRowTrack RowTrack => field ??= new PlaylistRowTrack(this);

    // Builds a row from a freshly resolved track, capturing its display facts and its already-known
    public static PlaylistTrack Describing(ITrack track)
    {
        var row = new PlaylistTrack(track.SourceId, track.Id.ToString());
        row.ApplyDisplay(track);
        return row;
    }

    // Copies the display facts off a resolved track onto this row. Used when adding a track and when
    // back-filling rows that pre-date the denormalised columns. The FilePath is deliberately not captured:
    // an album track's in-memory path is pool-relative, and the row cannot later resolve it (it carries no
    // MediaPoolId), so playback resolves the path lazily through the owning source instead — see
    // AudioPlayService.EnsurePlayableAsync.
    public void ApplyDisplay(ITrack track)
    {
        Name = track.Name;
        ArtistName = (track as IDescribedTrack)?.ArtistName ?? string.Empty;
        AlbumName = (track as IDescribedTrack)?.AlbumName ?? string.Empty;
        DurationTicks = track.Duration.Ticks;
        TrackNumber = track.Index;
    }

    // A persistence copy that keeps this row's identity and all its fields — used by the repository when
    // rebuilding the tracked collection so the denormalised display columns survive a save.
    public PlaylistTrack CopyPersistent()
        => new(SourceId, TrackId)
        {
            Id = Id,
            Index = Index,
            Name = Name,
            ArtistName = ArtistName,
            AlbumName = AlbumName,
            DurationTicks = DurationTicks,
            TrackNumber = TrackNumber,
            LinkedFilePath = LinkedFilePath
        };
}
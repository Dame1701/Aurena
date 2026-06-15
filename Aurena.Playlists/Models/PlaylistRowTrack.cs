// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;

namespace Aurena.Playlists.Models;

// The playable/display projection of a PlaylistTrack: identity plus display facts read straight from the
// row's denormalised columns, with FilePath filled in lazily at playback. Replaces the old per-row
// resolved ITrack — display no longer requires hitting the owning plugin; only the path does.
public sealed class PlaylistRowTrack : IDescribedTrack
{
    private readonly TrackId _id;
    private readonly PlaylistTrack _row;

    public PlaylistRowTrack(PlaylistTrack row)
    {
        _row = row;
        _id = TrackId.TryParse(row.TrackId, out var id) ? id : default;
    }

    public TrackId Id => _id;
    public string SourceId => _row.SourceId;
    public string Name => _row.Name;
    public int Index => _row.TrackNumber;
    public int DiscNumber => 0;
    public TimeSpan Duration => TimeSpan.FromTicks(_row.DurationTicks);

    // Captured at add time for a row created this session (PlaylistTrack.Describing); empty for a row
    // loaded from the database or produced by a smart-playlist query. AudioPlayService resolves an empty
    // path on demand at the load/preroll boundary, so a playlist need not resolve its tracks up front.
    public string FilePath { get; set; } = string.Empty;

    public int SubsongIndex => 0;

    public string AlbumName => _row.AlbumName;
    public string ArtistName => _row.ArtistName;
}

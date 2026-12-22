// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Data.Models;

internal sealed class AlbumTrack : IFileTrack, IRatableTrack, ILoudnessCapableTrack, IDescribedTrack
{
    public AlbumTrack(string filePath)
    {
        Id = TrackId.Generate();
        FilePath = filePath;
    }

    // Required for EF Core
#pragma warning disable CS8618
    private AlbumTrack()
    {
    }
#pragma warning restore CS8618

    public string? MbRecordingId { get; set; }

    public AlbumId AlbumId { get; set; }

    // A cheap signature of the backing file at the last scan (UTC ticks + size), so a re-scan can recognise
    // an unchanged track and skip the TagLib parse + sidecar read that otherwise runs for every file every
    // scan. Ticks (not DateTime) so the value round-trips SQLite's TEXT date storage exactly — sub-tick drift
    // would make every file look changed. Zero on a legacy row: never matches a real file, so the track is
    // re-read once and then recognised.
    public long FileModifiedTicks { get; set; }
    public long FileSizeBytes { get; set; }

    // Hydrated from the parent album when the track is resolved (AlbumTrackSource); the album/artist live
    // on Album, not the track row, so these are display conveniences rather than columns.
    public string AlbumName { get; set; } = string.Empty;

    public string ArtistName { get; set; } = string.Empty;

    public MediaPoolId MediaPoolId { get; set; }

    public TrackId Id { get; init; }

    public SourceId SourceId => AlbumFacetMapper.Source;

    public string Name { get; set; } = string.Empty;

    public int Index { get; set; }

    public int DiscNumber { get; set; }

    public TimeSpan Duration { get; set; }

    public string FilePath { get; set; }

    public int SubsongIndex => 0;

    // Hydrated from ILoudnessService; not persisted on the track row (lives in Aud_TrackLoudness).
    // Null = unanalysed.
    public Loudness? Loudness { get; set; }

    // Hydrated from IRatingService; not persisted on the track row (lives in Aud_TrackRating).
    public int Rating { get; set; }

    // A copy of this row as a resolved track carries it: with its album and artist for display and the
    // absolute path to its file. The row itself, as the database read it, is left as it was.
    internal AlbumTrack Resolved(string albumName, string artistName, string absoluteFilePath)
    {
        var resolved = (AlbumTrack)MemberwiseClone();
        resolved.AlbumName = albumName;
        resolved.ArtistName = artistName;
        resolved.FilePath = absoluteFilePath;
        return resolved;
    }
}

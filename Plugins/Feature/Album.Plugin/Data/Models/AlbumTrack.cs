// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Album.Plugin.Tracks;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Album.Plugin.Data.Models;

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

    public TrackSidecar? Sidecar { get; set; }

    public AlbumId AlbumId { get; set; }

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

    // Hydrated from IRatingService; not persisted on the track row (lives in Aud_TrackRating).
    public int Rating { get; set; }

    // Hydrated from ILoudnessService; not persisted on the track row (lives in Aud_TrackLoudness).
    // Null = unanalysed.
    public Loudness? Loudness { get; set; }
}
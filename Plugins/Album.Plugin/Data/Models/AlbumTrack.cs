// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;
using Audora.Core.TypedIds;
using MessagePack;

namespace Album.Plugin.Data.Models;

[MessagePackObject(true)]
public sealed class AlbumTrack : IFileTrack, IRatableTrack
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

    [IgnoreMember] public TrackSidecar? Sidecar { get; set; }

    public AlbumId AlbumId { get; set; }

    public MediaPoolId MediaPoolId { get; set; }

    public TrackId Id { get; init; }

    public string SourceId => "album";

    public string Name { get; set; } = string.Empty;

    public int Index { get; set; }

    public int DiscNumber { get; set; }

    public TimeSpan Duration { get; set; }

    public string FilePath { get; set; }

    public int SubsongIndex => 0;

    // Hydrated from IRatingService; not persisted on the track row (lives in Aud_TrackRating).
    [IgnoreMember] public int Rating { get; set; }
}
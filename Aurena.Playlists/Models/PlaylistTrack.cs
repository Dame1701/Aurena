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

    [NotMapped] [IgnoreMember] public ITrack? ResolvedTrack { get; set; }
}
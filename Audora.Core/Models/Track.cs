// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using MessagePack;

namespace Audora.Core.Models;

[MessagePackObject(true)]
public sealed class Track
{
    public Track(string filePath)
    {
        Id = TrackId.Generate();
        FilePath = filePath;
    }

    // Required for EF core
#pragma warning disable CS8618
    private Track()
    {
    }
#pragma warning restore CS8618

    public TrackId Id { get; init; }

    public string Name { get; set; } = "Unknown";

    public int Index { get; set; }

    public int DiscNumber { get; set; }

    public TimeSpan Duration { get; set; }

    public string FilePath { get; set; }

    public Guid? MediaPoolId { get; set; }

    public string? MbRecordingId { get; set; }

    [IgnoreMember] public TrackSidecar? Sidecar { get; set; }
}
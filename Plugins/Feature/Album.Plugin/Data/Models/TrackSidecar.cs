// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Album.Plugin.Data.Models;

internal class TrackSidecar
{
    public string MbRecordingId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public uint TrackNumber { get; set; }
    public uint DiscNumber { get; set; }
    public double Confidence { get; set; }
    public DateTimeOffset FingerprintedAt { get; set; }
    public List<string> Genres { get; set; } = [];

    public TrackSidecar Clone()
    {
        return new TrackSidecar
        {
            MbRecordingId = MbRecordingId,
            Title = Title,
            TrackNumber = TrackNumber,
            DiscNumber = DiscNumber,
            Confidence = Confidence,
            FingerprintedAt = FingerprintedAt,
            Genres = [..Genres]
        };
    }
}
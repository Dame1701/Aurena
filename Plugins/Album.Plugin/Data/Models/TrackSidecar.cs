// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Album.Plugin.Data.Models;

public class TrackSidecar
{
    public string MbRecordingId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Album { get; set; } = string.Empty;
    public uint Year { get; set; }
    public uint TrackNumber { get; set; }
    public uint DiscNumber { get; set; }
    public double Confidence { get; set; }
    public DateTimeOffset FingerprintedAt { get; set; }
    public List<ReleaseCandidate> ReleaseCandidates { get; set; } = [];
    public List<string> Genres { get; set; } = [];

    public TrackSidecar Clone()
    {
        return new TrackSidecar
        {
            MbRecordingId = MbRecordingId,
            Title = Title,
            Artist = Artist,
            Album = Album,
            Year = Year,
            TrackNumber = TrackNumber,
            DiscNumber = DiscNumber,
            Confidence = Confidence,
            FingerprintedAt = FingerprintedAt,
            ReleaseCandidates = [..ReleaseCandidates],
            Genres = [..Genres]
        };
    }
}
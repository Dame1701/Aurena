// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Metadata;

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
        => new()
        {
            MbRecordingId = MbRecordingId,
            Title = Title,
            TrackNumber = TrackNumber,
            DiscNumber = DiscNumber,
            Confidence = Confidence,
            FingerprintedAt = FingerprintedAt,
            Genres = [..Genres]
        };

    // Whether this sidecar says something the other does not, in the fields a review would confirm.
    public bool DiffersFrom(TrackSidecar other)
        => Title != other.Title
           || MbRecordingId != other.MbRecordingId
           || TrackNumber != other.TrackNumber
           || DiscNumber != other.DiscNumber
           || !Genres.SequenceEqual(other.Genres, StringComparer.OrdinalIgnoreCase);
}

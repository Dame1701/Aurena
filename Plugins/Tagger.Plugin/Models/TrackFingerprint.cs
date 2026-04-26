// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Tagger.Plugin.Models;

public class TrackFingerprint
{
    public int Id { get; set; }

    public string TrackId { get; set; } = string.Empty;

    public string Fingerprint { get; set; } = string.Empty;

    public double Duration { get; set; }

    public string? MbRecordingId { get; set; }

    public double? Confidence { get; set; }

    public DateTime FingerprintedAt { get; set; }

    public DateTime? TagsUpdatedAt { get; set; }
}

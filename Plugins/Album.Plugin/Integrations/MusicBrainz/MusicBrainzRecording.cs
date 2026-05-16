// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;

namespace Album.Plugin.Integrations.MusicBrainz;

public record MusicBrainzRecording(
    string MbRecordingId,
    string Title,
    string Artist,
    string Album,
    uint Year,
    int TrackNumber,
    double Confidence,
    IReadOnlyList<ReleaseCandidate> ReleaseCandidates,
    IReadOnlyList<string> Genres);
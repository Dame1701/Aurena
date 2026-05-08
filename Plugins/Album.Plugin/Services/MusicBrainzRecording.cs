// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Models;

namespace Album.Plugin.Services;

public record MusicBrainzRecording(
    string MbRecordingId,
    string Title,
    string Artist,
    string Album,
    uint Year,
    int TrackNumber,
    double Confidence,
    IReadOnlyList<ReleaseCandidate> ReleaseCandidates);
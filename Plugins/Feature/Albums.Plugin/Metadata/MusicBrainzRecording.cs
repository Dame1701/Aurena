// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;

namespace Albums.Plugin.Metadata;

internal record MusicBrainzRecording(
    string MbRecordingId,
    string Title,
    string Artist,
    string Album,
    uint Year,
    int TrackNumber,
    double Confidence,
    IReadOnlyList<ReleaseCandidate> ReleaseCandidates,
    IReadOnlyList<string> Genres);
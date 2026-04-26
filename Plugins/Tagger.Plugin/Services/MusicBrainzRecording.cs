// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Tagger.Plugin.Services;

public record MusicBrainzRecording(
    string MbRecordingId,
    string Title,
    string Artist,
    string Album,
    uint Year,
    int TrackNumber,
    double Confidence);

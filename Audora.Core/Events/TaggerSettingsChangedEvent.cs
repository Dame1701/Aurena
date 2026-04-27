// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

[MessagePackObject(true)]
public sealed record TaggerSettingsChangedEvent(
    string AcoustIdApiKey,
    double MinimumConfidence,
    int ScanParallelism,
    bool OverwriteTitle,
    bool OverwriteArtist,
    bool OverwriteAlbum,
    bool OverwriteYear,
    bool OverwriteTrackNumber) : AppEvent;

// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace MusicPlayer.Core;

public enum ScannerState
{
    LoadingAlbumsFromDb = 1,
    ScanningMusic = 2,
    RetrievingArtwork = 3,
    Stopping = 4,
    Idle = 5
}
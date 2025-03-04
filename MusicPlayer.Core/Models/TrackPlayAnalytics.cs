// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace MusicPlayer.Core.Models;

public sealed class TrackPlayAnalytics
{
    // Required for EF core
    private TrackPlayAnalytics()
    {
    }

    public Guid AlbumId { get; set; }

    public Guid TrackId { get; set; }

    public int PlayCount { get; set; }
}
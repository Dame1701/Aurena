// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Album.Plugin.Data.Models;

internal sealed class TrackPlayAnalytics
{
    // Required for EF core
    private TrackPlayAnalytics()
    {
    }

    public Guid AlbumId { get; set; }

    public Guid TrackId { get; set; }

    public int PlayCount { get; set; }
}
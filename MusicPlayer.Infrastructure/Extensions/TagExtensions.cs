// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using TagLib;

namespace MusicPlayer.Infrastructure.Extensions;

internal static class TagExtensions
{
    public static string GetLikelyArtist(this Tag tag)
    {
        if (tag.AlbumArtists.Length > 0)
        {
            return tag.AlbumArtists.First();
        }

        return tag.Performers.Length > 0 ? tag.Performers.First() : string.Empty;
    }
}
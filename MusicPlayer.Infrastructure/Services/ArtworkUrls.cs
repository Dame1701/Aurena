// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace MusicPlayer.Infrastructure.Services;

internal static class ArtworkUrls
{
    public static string GetItunesUrl(string albumName, int maxResults)
    {
        return $"https://itunes.apple.com/search?term={Uri.EscapeDataString(albumName)}&entity=album&limit={maxResults}";
    }
}
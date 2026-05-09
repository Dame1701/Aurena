// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Album.Plugin.Services.Artwork;

internal static class ArtworkUrls
{
    public static string GetItunesUrl(string albumName, int maxResults)
    {
        return
            $"https://itunes.apple.com/search?term={Uri.EscapeDataString(albumName)}&entity=album&limit={maxResults}";
    }

    public static string GetMusicBrainzUrl(string albumName, string artist, int maxResults)
    {
        var query = Uri.EscapeDataString($"release:\"{albumName}\" AND artist:\"{artist}\"");
        return $"https://musicbrainz.org/ws/2/release/?query={query}&fmt=json&limit={maxResults}";
    }

    public static string GetCoverArtArchiveUrl(string mbid)
    {
        return $"https://coverartarchive.org/release/{mbid}/front";
    }

    public static string GetCoverArtArchiveByReleaseGroupUrl(string mbReleaseGroupId)
    {
        return $"https://coverartarchive.org/release-group/{mbReleaseGroupId}/front";
    }

    public static string GetDeezerUrl(string albumName, string artist, int maxResults)
    {
        var term = Uri.EscapeDataString($"{artist} {albumName}");
        return $"https://api.deezer.com/search/album?q={term}&limit={maxResults}";
    }
}
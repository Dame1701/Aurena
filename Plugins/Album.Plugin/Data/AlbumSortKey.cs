// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;

namespace Album.Plugin.Data;

public static class AlbumSortKey
{
    public static readonly string[] Articles = ["The ", "A ", "An "];

    public static string For(string value)
    {
        return value.StripLeadingArticle(Articles).Trim().ToLowerInvariant();
    }

    public static AlbumSortMode ParseMode(string? value)
    {
        return value switch
        {
            "Artist" => AlbumSortMode.Artist,
            "Year" => AlbumSortMode.Year,
            "DateAdded" => AlbumSortMode.DateAdded,
            _ => AlbumSortMode.Album
        };
    }
}

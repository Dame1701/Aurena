// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.MediaLibrary;

namespace Albums.Plugin.Data;

internal static class AlbumSortKey
{
    private static readonly string[] Articles = ["The ", "A ", "An "];

    public static string For(string value)
    {
        var stripped = value.StripLeadingArticle(Articles).ToLowerInvariant();
        return new string(stripped.Where(char.IsLetterOrDigit).ToArray());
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

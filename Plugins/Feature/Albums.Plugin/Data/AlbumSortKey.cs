// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Aurena.Core;
using Aurena.Core.Extensions;
using Aurena.Core.MediaLibrary;

namespace Albums.Plugin.Data;

internal static class AlbumSortKey
{
    public static readonly string[] Articles = ["The ", "A ", "An "];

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

    // In-memory counterpart to AlbumRepository.OrderAlbums so every path that bypasses the DB query
    // (e.g. returning the cached set when a search is cleared) yields the same order.
    public static IEnumerable<AlbumSnapshot> Order(IEnumerable<AlbumSnapshot> albums,
        AlbumSortMode mode, bool descending)
    {
        return mode switch
        {
            AlbumSortMode.Artist => albums
                .OrderByDirection(descending, a => a.ArtistSortName, StringComparer.Ordinal)
                .ThenBy(a => a.Year).ThenBy(a => a.SortName),
            AlbumSortMode.Year => albums.OrderByDirection(descending, a => a.Year),
            AlbumSortMode.DateAdded => albums.OrderByDirection(descending, a => a.DateAdded),
            _ => albums
                .OrderByDirection(descending, a => a.SortName, StringComparer.Ordinal)
                .ThenBy(a => a.Year)
        };
    }
}
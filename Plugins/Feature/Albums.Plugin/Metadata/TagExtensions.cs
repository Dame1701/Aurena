// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using TagLib;

namespace Albums.Plugin.Metadata;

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
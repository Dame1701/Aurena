// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Search;

// The names of the fields the album and track indexes hold, so the search configuration that queries them and the
// code that writes the documents cannot drift apart.
internal static class AlbumSearchFields
{
    public const string Name = "Name";
    public const string Artist = "Artist";
    public const string Album = "Album";
}

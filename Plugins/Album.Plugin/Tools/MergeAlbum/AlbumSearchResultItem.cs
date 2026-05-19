// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;

namespace Album.Plugin.Tools.MergeAlbum;

public record AlbumSearchResultItem(AlbumId Id, string Name, string Artist, int Year)
{
    public string DisplayText => Year > 0
        ? $"{Name} — {Artist} ({Year})"
        : $"{Name} — {Artist}";
}

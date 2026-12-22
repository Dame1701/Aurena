// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Badges;
using Aurena.Extensibility;
using IconPacks.Avalonia.PhosphorIcons;

namespace Albums.Plugin.Search;

// Contributes album and track hits to the host's unified global search. Finds matches through the same fast
// index the in-app search uses (AlbumLibraryQueryService), then maps them to GlobalSearchResults; the host
// merges and ranks across all providers, so this one neither sorts nor scores across sources.
internal sealed class AlbumGlobalSearchProvider(AlbumLibraryQueryService queryService) : IGlobalSearchProvider
{
    // The Albums tab's identity glyph, shown on a coverless album tile in global search when no cached art
    // was resolved for it.
    private static readonly string AlbumIcon = nameof(PackIconPhosphorIconsKind.VinylRecord);

    public async Task<IReadOnlyList<GlobalSearchResult>> SearchAsync(
        string query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var results = await queryService.SearchForResultsAsync(query);
        return Map(results);
    }

    // An album hit opens the album with no focused track; a track hit opens its album focused on the track
    // and carries the file's format as its badge.
    internal static IReadOnlyList<GlobalSearchResult> Map(AlbumSearchResults results)
    {
        var mapped = new List<GlobalSearchResult>(results.Albums.Length + results.Tracks.Length);

        foreach (var album in results.Albums)
        {
            mapped.Add(new GlobalSearchResult
            {
                Title = album.Name,
                Subtitle = album.Artist,
                Badge = AlbumBadges.AlbumKind,
                CollectionId = album.CollectionId,
                FallbackIcon = AlbumIcon
            });
        }

        foreach (var result in results.Tracks)
        {
            mapped.Add(new GlobalSearchResult
            {
                Title = result.Track.Name,
                Subtitle = result.Album.Name,
                Badge = AlbumBadges.FileFormat(result.Track.FilePath),
                CollectionId = result.Album.CollectionId,
                FocusTrackId = result.Track.Id
            });
        }

        return mapped;
    }
}
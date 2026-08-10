// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Aurena.Extensibility;
using IconPacks.Avalonia.PhosphorIcons;

namespace Albums.Plugin.Search;

// Contributes album and track hits to the host's unified global search. Finds matches through the same fast
// index the in-app search uses (AlbumLibraryQueryService), then maps them to GlobalSearchResults; the host
// merges and ranks across all providers, so this one neither sorts nor scores across sources.
internal sealed class AlbumGlobalSearchProvider : IGlobalSearchProvider
{
    // A collection row's badge is a "kind" label (an album has no single file format), so an album result
    // is badged "Album" — distinguishing it in the merged list from a track row, which is badged with its
    // actual file format.
    private const string AlbumFormat = "Album";

    // The Albums tab's identity glyph, shown on a coverless album tile in global search when no cached art
    // was resolved for it.
    private static readonly string AlbumIcon = nameof(PackIconPhosphorIconsKind.VinylRecord);
    private readonly AlbumLibraryQueryService _queryService;

    public AlbumGlobalSearchProvider(AlbumLibraryQueryService queryService)
    {
        _queryService = queryService;
    }

    public async Task<IReadOnlyList<GlobalSearchResult>> SearchAsync(
        string query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var results = await _queryService.SearchForResultsAsync(query);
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
                Format = AlbumFormat,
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
                Format = FormatOf(result.Track.FilePath),
                CollectionId = result.Album.CollectionId,
                FocusTrackId = result.Track.Id
            });
        }

        return mapped;
    }

    // The badge for a track: its file extension upper-cased (e.g. "FLAC", "MP3"); empty when there is none.
    private static string FormatOf(string filePath)
        => Path.GetExtension(filePath).TrimStart('.').ToUpperInvariant();
}
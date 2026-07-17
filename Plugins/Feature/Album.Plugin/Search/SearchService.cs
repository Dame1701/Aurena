// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Search;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Search;

// Album-typed search service over two LuceneTextIndex instances (albums, tracks). The two-index
// search/diff/clear/dispose plumbing lives in EntitySearchService; this only adds the album staging
// (mapping album/track entities into index docs) and the album-named search aliases.
internal sealed class SearchService : EntitySearchService<AlbumId, TrackId>, ISearchService
{
    private static readonly EntitySearchConfig<AlbumId, TrackId> Config = new(
        "albums",
        "AlbumId",
        ["Name", "Artist"],
        AlbumId.Parse,
        "tracks",
        "TrackId",
        ["Name", "Album", "Artist"],
        TrackId.Parse);

    public SearchService() : this(AurenaPaths.SearchIndexDirectory)
    {
    }

    // The index-root overload exists so tests can point at a temp directory instead of the real
    // persisted index. DI uses the parameterless constructor.
    internal SearchService(string indexRoot) : base(indexRoot, Config)
    {
    }

    public IReadOnlySet<AlbumId> GetIndexedAlbumIds(IReadOnlyCollection<AlbumId> candidates)
        => GetIndexedCollectionIds(candidates);

    public List<AlbumId> SearchAlbums(string searchTerms) => SearchCollections(searchTerms);

    public void AddAlbumsToSearchIndex(params List<Models.AlbumSnapshot> albums)
    {
        foreach (var album in albums)
        {
            var fields = new List<LuceneField>
            {
                new("Name", album.Name, true)
            };
            if (!string.IsNullOrEmpty(album.Artist))
            {
                fields.Add(new LuceneField("Artist", album.Artist, true));
            }

            CollectionIndex.Upsert(CollectionIdField, album.Id.ToString(), fields);
        }

        CollectionIndex.Commit();
    }

    public void RemoveAlbumsFromSearchIndex(params List<AlbumId> albumIds)
    {
        foreach (var albumId in albumIds)
        {
            CollectionIndex.Delete(CollectionIdField, albumId.ToString());
        }

        CollectionIndex.Commit();
    }

    public void AddTracksToSearchIndex(IEnumerable<(ITrack track, Models.AlbumSnapshot album)> tracks)
    {
        foreach (var (track, album) in tracks)
        {
            var trackName = track.Name ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trackName))
            {
                continue;
            }

            var fields = new List<LuceneField>
            {
                new(CollectionIdField, album.Id.ToString(), false),
                new("Name", trackName, true)
            };

            if (!string.IsNullOrEmpty(album.Name))
            {
                fields.Add(new LuceneField("Album", album.Name, true));
            }

            if (!string.IsNullOrEmpty(album.Artist))
            {
                fields.Add(new LuceneField("Artist", album.Artist, true));
            }

            TrackIndex.Upsert(TrackIdField, track.Id.ToString(), fields);
        }

        TrackIndex.Commit();
    }

    public void RemoveTracksFromSearchIndex(IEnumerable<TrackId> trackIds)
    {
        foreach (var trackId in trackIds)
        {
            TrackIndex.Delete(TrackIdField, trackId.ToString());
        }

        TrackIndex.Commit();
    }
}
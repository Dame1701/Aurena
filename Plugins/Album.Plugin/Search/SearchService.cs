// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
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
        CollectionIndexName: "albums",
        CollectionIdField: "AlbumId",
        CollectionSearchFields: ["Name", "Artist"],
        ParseCollectionId: AlbumId.Parse,
        TrackIndexName: "tracks",
        TrackIdField: "TrackId",
        TrackSearchFields: ["Name", "Album", "Artist"],
        ParseTrackId: TrackId.Parse);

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

    public void AddAlbumsToSearchIndex(params List<Models.Album> albums)
    {
        foreach (var album in albums)
        {
            var fields = new List<LuceneField> { new("Name", album.Name, Tokenized: true) };
            if (!string.IsNullOrEmpty(album.Artist))
            {
                fields.Add(new LuceneField("Artist", album.Artist, Tokenized: true));
            }

            CollectionIndex.Upsert(CollectionIdField, album.Id.ToString(), fields);
        }

        CollectionIndex.Commit();
    }

    public void RemoveAlbumsFromSearchIndex(params List<Models.Album> albums)
    {
        foreach (var album in albums)
        {
            CollectionIndex.Delete(CollectionIdField, album.Id.ToString());
        }

        CollectionIndex.Commit();
    }

    public void AddTracksToSearchIndex(IEnumerable<(Models.AlbumTrack track, Models.Album album)> tracks)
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
                new(CollectionIdField, album.Id.ToString(), Tokenized: false),
                new("Name", trackName, Tokenized: true)
            };

            if (!string.IsNullOrEmpty(album.Name))
            {
                fields.Add(new LuceneField("Album", album.Name, Tokenized: true));
            }

            if (!string.IsNullOrEmpty(album.Artist))
            {
                fields.Add(new LuceneField("Artist", album.Artist, Tokenized: true));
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

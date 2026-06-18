// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Search;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Search;

// Thin album-typed wrapper over two generic LuceneTextIndex instances (one for albums, one for
// tracks). All Lucene plumbing lives in LuceneTextIndex; this just maps album entities/ids to the
// string-keyed primitive and back.
internal sealed class SearchService : ISearchService
{
    private const string AlbumIdField = "AlbumId";
    private const string TrackIdField = "TrackId";

    private static readonly string[] AlbumSearchFields = ["Name", "Artist"];
    private static readonly string[] TrackSearchFields = ["Name", "Album", "Artist"];

    private readonly LuceneTextIndex _albumIndex;
    private readonly LuceneTextIndex _trackIndex;

    public SearchService() : this(AurenaPaths.SearchIndexDirectory)
    {
    }

    // The index-root overload exists so tests can point at a temp directory instead of the real
    // persisted index. DI uses the parameterless constructor.
    internal SearchService(string indexRoot)
    {
        _albumIndex = new LuceneTextIndex(indexRoot, "albums");
        _trackIndex = new LuceneTextIndex(indexRoot, "tracks");
    }

    // The set of album ids currently present in the persisted index. The index build diffs this
    // against the DB to index only what's missing (resumable after a crash) and remove what's stale,
    // rather than wiping and rebuilding from scratch.
    public IReadOnlySet<AlbumId> GetIndexedAlbumIds(IReadOnlyCollection<AlbumId> candidates)
    {
        var present = _albumIndex.GetIndexedIds(AlbumIdField, candidates.Select(id => id.ToString()).ToList());
        return candidates.Where(id => present.Contains(id.ToString())).ToHashSet();
    }

    public List<AlbumId> SearchAlbums(string searchTerms)
    {
        return _albumIndex.Search(searchTerms, AlbumSearchFields)
            .Select(doc => AlbumId.Parse(doc[AlbumIdField]))
            .ToList();
    }

    public List<(TrackId TrackId, AlbumId AlbumId)> SearchTracks(string searchTerms)
    {
        return _trackIndex.Search(searchTerms, TrackSearchFields)
            .Select(doc => (TrackId.Parse(doc[TrackIdField]), AlbumId.Parse(doc[AlbumIdField])))
            .ToList();
    }

    // Empties both sub-indexes so a subsequent full build re-indexes every album and track from the
    // database, rather than skipping those already present.
    public void ClearIndex()
    {
        _albumIndex.Clear();
        _trackIndex.Clear();
    }

    public void AddAlbumsToSearchIndex(params List<Models.Album> albums)
    {
        foreach (var album in albums)
        {
            var fields = new List<LuceneField> { new("Name", album.Name, Tokenized: true) };
            if (!string.IsNullOrEmpty(album.Artist))
            {
                fields.Add(new LuceneField("Artist", album.Artist, Tokenized: true));
            }

            _albumIndex.Upsert(AlbumIdField, album.Id.ToString(), fields);
        }

        _albumIndex.Commit();
    }

    public void RemoveAlbumsFromSearchIndex(params List<Models.Album> albums)
    {
        foreach (var album in albums)
        {
            _albumIndex.Delete(AlbumIdField, album.Id.ToString());
        }

        _albumIndex.Commit();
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
                new(AlbumIdField, album.Id.ToString(), Tokenized: false),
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

            _trackIndex.Upsert(TrackIdField, track.Id.ToString(), fields);
        }

        _trackIndex.Commit();
    }

    public void RemoveTracksFromSearchIndex(IEnumerable<TrackId> trackIds)
    {
        foreach (var trackId in trackIds)
        {
            _trackIndex.Delete(TrackIdField, trackId.ToString());
        }

        _trackIndex.Commit();
    }

    public void Dispose()
    {
        _albumIndex.Dispose();
        _trackIndex.Dispose();
    }
}

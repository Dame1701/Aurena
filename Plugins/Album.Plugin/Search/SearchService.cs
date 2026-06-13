// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.TypedIds;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;
using Directory = System.IO.Directory;
using Models = Album.Plugin.Data.Models;
using Lock = System.Threading.Lock;

namespace Album.Plugin.Search;

internal sealed class SearchService : ISearchService
{
    private const LuceneVersion AppLuceneVersion = LuceneVersion.LUCENE_48;
    private const int MaxSearchResults = 20;

    // Album index
    private readonly FSDirectory _albumDirectory;
    private readonly string[] _albumSearchFields = ["Name", "Artist"];
    private readonly IndexWriter _albumWriter;

    private readonly Lock _sync = new();

    // Track index
    private readonly FSDirectory _trackDirectory;
    private readonly string[] _trackSearchFields = ["Name", "Album", "Artist"];
    private readonly IndexWriter _trackWriter;
    private DirectoryReader _albumReader;
    private IndexSearcher _albumSearcher;
    private DirectoryReader _trackReader;
    private IndexSearcher _trackSearcher;

    public SearchService() : this(AurenaPaths.SearchIndexDirectory)
    {
    }

    // The index-root overload exists so tests can point at a temp directory instead of the real
    // persisted index. DI uses the parameterless constructor.
    internal SearchService(string indexRoot)
    {
        _albumDirectory = OpenIndexDirectory(indexRoot, "albums");
        _albumWriter = CreateWriter(_albumDirectory);
        _albumReader = DirectoryReader.Open(_albumWriter, true);
        _albumSearcher = new IndexSearcher(_albumReader);

        _trackDirectory = OpenIndexDirectory(indexRoot, "tracks");
        _trackWriter = CreateWriter(_trackDirectory);
        _trackReader = DirectoryReader.Open(_trackWriter, true);
        _trackSearcher = new IndexSearcher(_trackReader);
    }

    // The set of album ids currently present in the persisted index. The index build diffs this
    // against the DB to index only what's missing (resumable after a crash) and remove what's stale,
    // rather than wiping and rebuilding from scratch.
    //
    // Returns which of the given album ids are already present (and live) in the index. The build
    // calls this per chunk so it never has to scan the whole index up front — each id is a single
    // term seek (fast even on a many-segment index), and a term whose only doc is deleted is treated
    // as absent (so a deleted album's lingering term doesn't mask a needed re-index).
    public IReadOnlySet<AlbumId> GetIndexedAlbumIds(IReadOnlyCollection<AlbumId> candidates)
    {
        var present = new HashSet<AlbumId>();
        if (candidates.Count == 0)
        {
            return present;
        }

        lock (_sync)
        {
            RefreshAlbumSearcher();

            var terms = MultiFields.GetTerms(_albumReader, "AlbumId");
            if (terms is null)
            {
                return present;
            }

            var liveDocs = MultiFields.GetLiveDocs(_albumReader);
            var termsEnum = terms.GetEnumerator();
            DocsEnum? docs = null;

            foreach (var id in candidates)
            {
                if (!termsEnum.SeekExact(new BytesRef(id.ToString())))
                {
                    continue;
                }

                docs = termsEnum.Docs(liveDocs, docs);
                if (docs.NextDoc() != DocIdSetIterator.NO_MORE_DOCS)
                {
                    present.Add(id);
                }
            }
        }

        return present;
    }

    public List<AlbumId> SearchAlbums(string searchTerms)
    {
        if (string.IsNullOrWhiteSpace(searchTerms))
        {
            return [];
        }

        var terms = searchTerms.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries);
        var foundIds = new List<AlbumId>();

        lock (_sync)
        {
            RefreshAlbumSearcher();

            var booleanQuery = new BooleanQuery();
            foreach (var term in terms)
            {
                // Lower-case to match the StandardAnalyzer-lowercased index; PrefixQuery/FuzzyQuery are
                // not analyzed, so a capitalised term would otherwise miss (case-sensitive search).
                var escapedTerm = QueryParserBase.Escape(term.ToLowerInvariant());

                foreach (var field in _albumSearchFields)
                {
                    var prefixQuery = new PrefixQuery(new Term(field, escapedTerm)) { Boost = 1.5f };
                    booleanQuery.Add(prefixQuery, Occur.SHOULD);

                    var fuzzyQuery = new FuzzyQuery(new Term(field, escapedTerm), 1) { Boost = 1.0f };
                    booleanQuery.Add(fuzzyQuery, Occur.SHOULD);
                }
            }

            var hits = _albumSearcher.Search(booleanQuery, MaxSearchResults).ScoreDocs;

            foreach (var hit in hits)
            {
                var foundDoc = _albumSearcher.Doc(hit.Doc);
                var albumIdStr = foundDoc.Get("AlbumId");
                if (!string.IsNullOrEmpty(albumIdStr))
                {
                    foundIds.Add(AlbumId.Parse(albumIdStr));
                }
            }
        }

        return foundIds;
    }

    public List<(TrackId TrackId, AlbumId AlbumId)> SearchTracks(string searchTerms)
    {
        if (string.IsNullOrWhiteSpace(searchTerms))
        {
            return [];
        }

        var terms = searchTerms.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries);
        var foundIds = new List<(TrackId, AlbumId)>();

        lock (_sync)
        {
            RefreshTrackSearcher();

            var booleanQuery = new BooleanQuery();
            foreach (var term in terms)
            {
                // Lower-case to match the StandardAnalyzer-lowercased index; PrefixQuery/FuzzyQuery are
                // not analyzed, so a capitalised term would otherwise miss (case-sensitive search).
                var escapedTerm = QueryParserBase.Escape(term.ToLowerInvariant());

                foreach (var field in _trackSearchFields)
                {
                    var prefixQuery = new PrefixQuery(new Term(field, escapedTerm)) { Boost = 1.5f };
                    booleanQuery.Add(prefixQuery, Occur.SHOULD);

                    var fuzzyQuery = new FuzzyQuery(new Term(field, escapedTerm), 1) { Boost = 1.0f };
                    booleanQuery.Add(fuzzyQuery, Occur.SHOULD);
                }
            }

            var hits = _trackSearcher.Search(booleanQuery, MaxSearchResults).ScoreDocs;

            foreach (var hit in hits)
            {
                var foundDoc = _trackSearcher.Doc(hit.Doc);
                var trackIdStr = foundDoc.Get("TrackId");
                var albumIdStr = foundDoc.Get("AlbumId");
                if (!string.IsNullOrEmpty(trackIdStr) && !string.IsNullOrEmpty(albumIdStr))
                {
                    foundIds.Add((TrackId.Parse(trackIdStr), AlbumId.Parse(albumIdStr)));
                }
            }
        }

        return foundIds;
    }

    public void AddAlbumsToSearchIndex(params List<Models.Album> albums)
    {
        lock (_sync)
        {
            foreach (var album in albums)
            {
                var fields = new List<Field>
                {
                    new StringField("AlbumId", album.Id.ToString(), Field.Store.YES),
                    new TextField("Name", album.Name, Field.Store.YES)
                };

                if (!string.IsNullOrEmpty(album.Artist))
                {
                    fields.Add(new TextField("Artist", album.Artist, Field.Store.YES));
                }

                _albumWriter.UpdateDocument(new Term("AlbumId", album.Id.ToString()), fields);
            }

            _albumWriter.Commit();
            RefreshAlbumSearcher();
        }
    }

    public void RemoveAlbumsFromSearchIndex(params List<Models.Album> albums)
    {
        lock (_sync)
        {
            foreach (var album in albums)
            {
                _albumWriter.DeleteDocuments(new Term("AlbumId", album.Id.ToString()));
            }

            _albumWriter.Commit();
            RefreshAlbumSearcher();
        }
    }

    public void AddTracksToSearchIndex(IEnumerable<(Models.AlbumTrack track, Models.Album album)> tracks)
    {
        lock (_sync)
        {
            foreach (var (track, album) in tracks)
            {
                var trackName = track.Name ?? string.Empty;
                if (string.IsNullOrWhiteSpace(trackName))
                {
                    continue;
                }

                var fields = new List<Field>
                {
                    new StringField("TrackId", track.Id.ToString(), Field.Store.YES),
                    new StringField("AlbumId", album.Id.ToString(), Field.Store.YES),
                    new TextField("Name", trackName, Field.Store.YES)
                };

                if (!string.IsNullOrEmpty(album.Name))
                {
                    fields.Add(new TextField("Album", album.Name, Field.Store.YES));
                }

                if (!string.IsNullOrEmpty(album.Artist))
                {
                    fields.Add(new TextField("Artist", album.Artist, Field.Store.YES));
                }

                _trackWriter.UpdateDocument(new Term("TrackId", track.Id.ToString()), fields);
            }

            _trackWriter.Commit();
            RefreshTrackSearcher();
        }
    }

    public void RemoveTracksFromSearchIndex(IEnumerable<TrackId> trackIds)
    {
        lock (_sync)
        {
            foreach (var trackId in trackIds)
            {
                _trackWriter.DeleteDocuments(new Term("TrackId", trackId.ToString()));
            }

            _trackWriter.Commit();
            RefreshTrackSearcher();
        }
    }

    public void Dispose()
    {
        _albumWriter.Dispose();
        _albumReader.Dispose();
        _albumDirectory.Dispose();

        _trackWriter.Dispose();
        _trackReader.Dispose();
        _trackDirectory.Dispose();
    }

    private static FSDirectory OpenIndexDirectory(string indexRoot, string name)
    {
        var path = Path.Combine(indexRoot, name);
        var directory = Directory.CreateDirectory(path);
        return FSDirectory.Open(directory);
    }

    private static IndexWriter CreateWriter(FSDirectory directory)
    {
        // A hard crash can leave a stale write.lock behind; clearing it keeps search from being
        // dead-on-arrival next launch. Safe because the app is single-instance.
        if (IndexWriter.IsLocked(directory))
        {
            IndexWriter.Unlock(directory);
        }

        return new IndexWriter(directory,
            new IndexWriterConfig(AppLuceneVersion, new StandardAnalyzer(AppLuceneVersion)));
    }

    private void RefreshAlbumSearcher()
    {
        var newReader = DirectoryReader.OpenIfChanged(_albumReader, _albumWriter, true);
        if (newReader is null)
        {
            return;
        }

        _albumReader.Dispose();
        _albumReader = newReader;
        _albumSearcher = new IndexSearcher(_albumReader);
    }

    private void RefreshTrackSearcher()
    {
        var newReader = DirectoryReader.OpenIfChanged(_trackReader, _trackWriter, true);
        if (newReader is null)
        {
            return;
        }

        _trackReader.Dispose();
        _trackReader = newReader;
        _trackSearcher = new IndexSearcher(_trackReader);
    }
}
// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Models = Album.Plugin.Data.Models;
using Audora.Core.TypedIds;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;
using Lock = System.Threading.Lock;

namespace Album.Plugin.Services.Search;

internal sealed class SearchService : ISearchService
{
    private const LuceneVersion AppLuceneVersion = LuceneVersion.LUCENE_48;
    private const int MaxSearchResults = 20;

    // Album index
    private readonly RAMDirectory _albumDirectory;
    private readonly string[] _albumSearchFields = ["Name", "Artist"];
    private readonly IndexWriter _albumWriter;

    private readonly Lock _sync = new();

    // Track index
    private readonly RAMDirectory _trackDirectory;
    private readonly string[] _trackSearchFields = ["Name", "Album", "Artist"];
    private readonly IndexWriter _trackWriter;
    private DirectoryReader _albumReader;
    private IndexSearcher _albumSearcher;
    private DirectoryReader _trackReader;
    private IndexSearcher _trackSearcher;

    public SearchService()
    {
        var analyzer = new StandardAnalyzer(AppLuceneVersion);

        _albumDirectory = new RAMDirectory();
        _albumWriter = new IndexWriter(_albumDirectory, new IndexWriterConfig(AppLuceneVersion, analyzer));
        _albumReader = DirectoryReader.Open(_albumWriter, true);
        _albumSearcher = new IndexSearcher(_albumReader);

        _trackDirectory = new RAMDirectory();
        _trackWriter = new IndexWriter(_trackDirectory,
            new IndexWriterConfig(AppLuceneVersion, new StandardAnalyzer(AppLuceneVersion)));
        _trackReader = DirectoryReader.Open(_trackWriter, true);
        _trackSearcher = new IndexSearcher(_trackReader);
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
                var escapedTerm = QueryParserBase.Escape(term);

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
                var escapedTerm = QueryParserBase.Escape(term);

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

    public void AddTracksToSearchIndex(IEnumerable<(AlbumTrack track, Models.Album album)> tracks)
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
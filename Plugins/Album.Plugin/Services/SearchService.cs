// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;
using Lock = System.Threading.Lock;

namespace Album.Plugin.Services;

internal sealed class SearchService : ISearchService
{
    private const LuceneVersion AppLuceneVersion = LuceneVersion.LUCENE_48;
    private const int MaxSearchResults = 20;

    private readonly RAMDirectory _directory;

    private readonly string[] _searchFields = ["Name", "Artist"];
    private readonly Lock _sync = new();
    private readonly IndexWriter _writer;

    private DirectoryReader _reader;
    private IndexSearcher _searcher;

    public SearchService()
    {
        var analyzer = new StandardAnalyzer(AppLuceneVersion);
        var indexConfig = new IndexWriterConfig(AppLuceneVersion, analyzer);

        _directory = new RAMDirectory();
        _writer = new IndexWriter(_directory, indexConfig);

        // Open initial reader and searcher based on the writer.
        _reader = DirectoryReader.Open(_writer, true);
        _searcher = new IndexSearcher(_reader);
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
            RefreshSearcher();

            var booleanQuery = new BooleanQuery();
            foreach (var term in terms)
            {
                // Escape to prevent special characters from interfering.
                var escapedTerm = QueryParserBase.Escape(term);

                foreach (var field in _searchFields)
                {
                    // Using PrefixQuery for terms starting with the entered string.
                    var prefixQuery = new PrefixQuery(new Term(field, escapedTerm))
                    {
                        Boost = 1.5f
                    };
                    booleanQuery.Add(prefixQuery, Occur.SHOULD);

                    // FuzzyQuery to allow for small typos.
                    var fuzzyQuery = new FuzzyQuery(new Term(field, escapedTerm), 1)
                    {
                        Boost = 1.0f
                    };
                    booleanQuery.Add(fuzzyQuery, Occur.SHOULD);
                }
            }

            var hits = _searcher.Search(booleanQuery, MaxSearchResults).ScoreDocs;

            foreach (var hit in hits)
            {
                var foundDoc = _searcher.Doc(hit.Doc);
                var albumIdStr = foundDoc.Get("AlbumId");
                if (!string.IsNullOrEmpty(albumIdStr))
                {
                    foundIds.Add(AlbumId.Parse(albumIdStr));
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

                _writer.AddDocument(fields);
            }

            _writer.Commit();
            RefreshSearcher();
        }
    }

    public void RemoveAlbumsFromSearchIndex(params List<Models.Album> albums)
    {
        lock (_sync)
        {
            foreach (var album in albums)
            {
                _writer.DeleteDocuments(new Term("AlbumId", album.Id.ToString()));
            }

            _writer.Commit();
            RefreshSearcher();
        }
    }

    public void Dispose()
    {
        _writer.Dispose();
        _reader.Dispose();
        _directory.Dispose();
    }

    private void RefreshSearcher()
    {
        var newReader = DirectoryReader.OpenIfChanged(_reader, _writer, true);
        if (newReader is null)
        {
            return;
        }

        _reader.Dispose();
        _reader = newReader;
        _searcher = new IndexSearcher(_reader);
    }
}
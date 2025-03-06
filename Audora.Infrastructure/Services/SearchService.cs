// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;

namespace Audora.Infrastructure.Services;

internal sealed class SearchService : ISearchService
{
    private const LuceneVersion LuceneVersion = Lucene.Net.Util.LuceneVersion.LUCENE_48;
    private const int MaxSearchResults = 20;
    
    private readonly string[] _searchFields = [ "Name", "Artist" ];
    
    private readonly IndexWriter _writer;
    private readonly RAMDirectory _directory;

    public List<AlbumId> SearchAlbums(string searchTerms)
    {
        var escapedSearchTerms = QueryParserBase.Escape(searchTerms);
        
        var foundIds = new List<AlbumId>();
        if (string.IsNullOrWhiteSpace(searchTerms))
        {
            return foundIds;
        }
        
        var booleanQuery = new BooleanQuery();
        foreach (var field in _searchFields)
        {
            var prefixQuery = new PrefixQuery(new Term(field, escapedSearchTerms));
            booleanQuery.Add(prefixQuery, Occur.SHOULD);
            
            var fuzzyQuery = new FuzzyQuery(new Term(field, escapedSearchTerms), 2);
            booleanQuery.Add(fuzzyQuery, Occur.SHOULD);
        }
        
        using var reader = DirectoryReader.Open(_directory);
        var searcher = new IndexSearcher(reader);
        var hits = searcher.Search(booleanQuery, MaxSearchResults).ScoreDocs;
        
        foreach (var hit in hits)
        {
            var foundDoc = searcher.Doc(hit.Doc);
            var albumId = foundDoc.Get("AlbumId");
            foundIds.Add(AlbumId.Parse(albumId));
        }

        return foundIds;
    }

    public SearchService()
    {
        var analyzer = new StandardAnalyzer(LuceneVersion);
        var indexConfig = new IndexWriterConfig(LuceneVersion, analyzer);
        
        _directory = new RAMDirectory();
        _writer = new IndexWriter(_directory, indexConfig);
    }

    public void AddAlbumsToSearchIndex(params List<Album> albums)
    {
        foreach (var album in albums)
        {
            var doc = new Document
            {
                new StringField("AlbumId", album.Id.ToString(), Field.Store.YES),
                new TextField("Name", album.Name, Field.Store.YES),
                new TextField("Artist", album.Artist, Field.Store.YES)
            };

            _writer.AddDocument(doc);
        }
        
        _writer.Commit();
    }

    public void Dispose()
    {
        _writer.Dispose();
    }
}
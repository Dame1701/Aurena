// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Lucene.Net.Analysis;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Services;

namespace MusicPlayer.Infrastructure.Services;

internal sealed class SearchService : ISearchService
{
    private readonly string[] _searchFields = [ "Name", "Artist" ];
    private const LuceneVersion LuceneVersion = Lucene.Net.Util.LuceneVersion.LUCENE_48;
    
    private readonly IndexWriter _writer;
    private readonly RAMDirectory _directory;
    private readonly Analyzer _analyzer;
    
    public List<Guid> SearchAlbums(string searchTerms)
    {
        var foundIds = new List<Guid>();
        if (string.IsNullOrWhiteSpace(searchTerms))
        {
            return foundIds;
        }
        
        var parser = new MultiFieldQueryParser(LuceneVersion, _searchFields, _analyzer);
        var query = parser.Parse(searchTerms);
        
        // TODO reuse this and open a new one only if index changed.
        //using var reader = DirectoryReader.OpenIfChanged(_directory);
        using var reader = DirectoryReader.Open(_directory);
        var searcher = new IndexSearcher(reader);
        var hits = searcher.Search(query, 10).ScoreDocs;

        foreach (var hit in hits)
        {
            var foundDoc = searcher.Doc(hit.Doc);
            var albumId = foundDoc.Get("AlbumId");
            foundIds.Add(Guid.Parse(albumId));
        }
        
        return foundIds;
    }
    
    public SearchService()
    {
        var luceneVersion = LuceneVersion.LUCENE_48;

        _analyzer = new StandardAnalyzer(luceneVersion);

        _directory = new RAMDirectory();
        
        var indexConfig = new IndexWriterConfig(luceneVersion, _analyzer);
        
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
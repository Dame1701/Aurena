using Lucene.Net.Analysis.Standard;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.Store;
using Lucene.Net.Util;
using MusicPlayer.Core;
using MusicPlayer.Core.ApplicationEventHandlers;
using MusicPlayer.Core.ApplicationEvents;
using MusicPlayer.Core.Models;

namespace MusicPlayer.Infrastructure.Services;

public class SearchService : ISearchService
{
    private readonly IndexWriter _writer;
    
    public string SearchTerm { get; set; } = string.Empty;

    public SearchService(IMediaScanner mediaScanner)
    {
        var luceneVersion = LuceneVersion.LUCENE_48;

        var analyzer = new StandardAnalyzer(luceneVersion);
        
        var directory = new RAMDirectory();
        var indexConfig = new IndexWriterConfig(luceneVersion, analyzer);
        _writer = new IndexWriter(directory, indexConfig);
        
        var albumAddedHandler = new AlbumAddedApplicationEventHandler();
        albumAddedHandler.AlbumAdded += RaiseAlbumAdded;
        
        mediaScanner.RegisterEventHandler(albumAddedHandler);
    }
    
    // TODO this will be called by the MediaScanner
    public void IndexAlbum(Album album)
    {
        var doc = new Document
        {
            new TextField("Name", album.Name, Field.Store.YES),
            new TextField("Artist", album.Artist, Field.Store.YES)
        };
        
        _writer.AddDocument(doc);
    }
    
    public void Dispose()
    {
        _writer.Dispose();
    }
    
    private void RaiseAlbumAdded(object? sender, AlbumAddedEvent args)
    {
    }
}
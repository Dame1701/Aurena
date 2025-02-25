namespace MusicPlayer.Core;

public interface ISearchService : IDisposable
{
    void SearchAlbums(string searchTerms);
}
namespace MusicPlayer.Core.Services;

public interface IMediaLibrary
{
    string DirectoryPath { get; set; }

    void GetAlbumsFromDb();

    void SearchAlbums(string searchTerms);
    
    void Scan();

    void Stop();
}
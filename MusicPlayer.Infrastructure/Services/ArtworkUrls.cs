namespace MusicPlayer.Infrastructure.Services;

public static class ArtworkUrls
{
    public static string GetItunesUrl(string albumName, int maxResults)
    {
        return $"https://itunes.apple.com/search?term={Uri.EscapeDataString(albumName)}&entity=album&limit={maxResults}";
    }
}
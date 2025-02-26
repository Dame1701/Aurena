namespace MusicPlayer.Infrastructure.Services;

public static class ArtworkUrls
{
    public static string GetItunesUrl(string album, string artist)
    {
        return $"https://itunes.apple.com/search?term={Uri.EscapeDataString(artist + " " + album)}&entity=album&limit=1";
    }
}
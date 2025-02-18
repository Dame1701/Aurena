using MusicPlayer.Domain;
using MusicPlayer.Infrastructure.Extensions;

namespace MusicPlayer.Infrastructure.Services;

public class MediaScanner : IMediaScanner
{
    private readonly string _rootPath;
    
    public MediaScanner(string rootPath)
    {
        _rootPath = rootPath;
    }

    /*
    public async Task GetArtwork()
    {
        Task.Run(async () =>
        {
            var file = TagLib.File.Create(_playerEngine.MediaPath);

           
            // If file contains artwork in tags this will extract it
            // var bin = file.Tag.Pictures[0].Data.Data;
            // File.WriteAllBytes("album_artwork.jpg", bin);
           

            await GetArtworkFromITunes(file.Tag.Album, file.Tag.GetLikelyArtist());
        });
    }
    */
    private async Task GetArtworkFromITunes(string album, string artist)
    {
        var url = $"https://itunes.apple.com/search?term={Uri.EscapeDataString(artist + " " + album)}&entity=album&limit=1";

        using var client = new HttpClient();
        var response = await client.GetStringAsync(url);
        
        if (response.Contains("artworkUrl100"))
        {
            var artworkUrl = response.Split(["\"artworkUrl100\":\""], StringSplitOptions.None)[1]
                .Split('\"')[0]
                .Replace("100x100", "600x600"); // Get higher resolution

            var imageData = await client.GetByteArrayAsync(artworkUrl);
            //await File.WriteAllBytesAsync("album_artwork.jpg", imageData);
            //Console.WriteLine("Downloaded album artwork.");
        }
        else
        {
            //Console.WriteLine("Artwork not found.");
        }
    }
}
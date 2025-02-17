using System.Linq;
using TagLib;

namespace MusicPlayer.Extensions;

internal static class TagExtensions
{
    public static string GetLikelyArtist(this Tag tag)
    {
        if (tag.AlbumArtists.Length > 0)
        {
            return tag.AlbumArtists.First();
        }

        if (tag.Performers.Length > 0)
        {
            return tag.Performers.First();
        }
        
        return string.Empty;
    }
}
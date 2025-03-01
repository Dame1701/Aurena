using Avalonia.Media.Imaging;

namespace MusicPlayer.Infrastructure.Cache;

public class ImageCache(int capacity) : Cache<Bitmap>(capacity)
{
}
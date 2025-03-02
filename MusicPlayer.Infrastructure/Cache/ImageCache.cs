using Avalonia.Media.Imaging;

namespace MusicPlayer.Infrastructure.Cache;

public sealed class ImageCache(int capacity) : Cache<Bitmap>(capacity);
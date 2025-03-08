using System.Collections.Generic;
using System.IO;
using Avalonia.Media.Imaging;
using System.Threading;

namespace Audora.Cache;

public static class ImageCache
{
    private static readonly Dictionary<string, ImageRefCount> ImageCacheStore = new();
    private static readonly ReaderWriterLockSlim CacheLock = new();

    public static Bitmap? AddImageToCache(string uri)
    {
        CacheLock.EnterReadLock();
        try
        {
            if (ImageCacheStore.TryGetValue(uri, out var imageRefCount))
            {
                Interlocked.Increment(ref imageRefCount.RefCount);
                return imageRefCount.Image;
            }
        }
        finally
        {
            CacheLock.ExitReadLock();
        }

        // Need to create a new entry, acquire write lock
        CacheLock.EnterWriteLock();
        try
        {
            if (!ImageCacheStore.TryGetValue(uri, out var imageRefCount))
            {
                if (File.Exists(uri))
                {
                    using var stream = File.OpenRead(uri);
                    var image = new Bitmap(stream);
                    ImageCacheStore[uri] = new ImageRefCount { Image = image, RefCount = 1 };
                    return image;
                }
            }
            else
            {
                Interlocked.Increment(ref imageRefCount.RefCount);
                return imageRefCount.Image;
            }
        }
        finally
        {
            CacheLock.ExitWriteLock();
        }

        return null;
    }

    public static void RemoveImageFromCache(string path)
    {
        CacheLock.EnterWriteLock();
        try
        {
            if (ImageCacheStore.TryGetValue(path, out var imageRefCount))
            {
                if (Interlocked.Decrement(ref imageRefCount.RefCount) == 0)
                {
                    imageRefCount.Image?.Dispose();
                    imageRefCount.Image = null;
                    ImageCacheStore.Remove(path);
                }
            }
        }
        finally
        {
            CacheLock.ExitWriteLock();
        }
    }
}

public class ImageRefCount
{
    public Bitmap? Image { get; set; }
    public int RefCount;
}
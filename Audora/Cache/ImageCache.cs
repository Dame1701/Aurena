using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;

namespace Audora.Cache;

public static class ImageCache
{
    private static readonly ConcurrentDictionary<string, ImageRefCount> ImageCacheStore = new();
    private static readonly LinkedList<string> AccessOrder = [];
    private static readonly ReaderWriterLockSlim CacheLock = new();
    private static int _currentCacheSize = 0;
    private static readonly int MaxCacheSize = 200; 
    
    public static Bitmap? AddImageToCache(string uri)
    {
        CacheLock.EnterUpgradeableReadLock();
        try
        {
            if (ImageCacheStore.TryGetValue(uri, out var imageRefCount))
            {
                Interlocked.Increment(ref imageRefCount.RefCount);
                MoveToMostRecentlyUsed(uri);
                return imageRefCount.Image;
            }
        }
        finally
        {
            CacheLock.ExitUpgradeableReadLock();
        }

        CacheLock.EnterWriteLock();
        try
        {
            if (!ImageCacheStore.ContainsKey(uri) && File.Exists(uri))
            {
                using var stream = File.OpenRead(uri);
                var image = new Bitmap(stream);

                EnsureCacheLimitAsync(); // Run cleanup in the background

                ImageCacheStore[uri] = new ImageRefCount { Image = image, RefCount = 1 };
                AccessOrder.AddLast(uri);
                Interlocked.Increment(ref _currentCacheSize);
                return image;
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
                Interlocked.Decrement(ref imageRefCount.RefCount);
            }
        }
        finally
        {
            CacheLock.ExitWriteLock();
        }
    }

    private static void EnsureCacheLimitAsync()
    {
        Task.Run(() =>
        {
            CacheLock.EnterWriteLock();
            try
            {
                while (_currentCacheSize >= MaxCacheSize && AccessOrder.Count > 0)
                {
                    var oldestUri = AccessOrder.First?.Value;
                    AccessOrder.RemoveFirst();

                    if (oldestUri is not null &&
                        ImageCacheStore.TryGetValue(oldestUri, out var imageRefCount) &&
                        imageRefCount.RefCount == 0)
                    {
                        imageRefCount.Image?.Dispose();
                        ImageCacheStore.TryRemove(oldestUri, out _);
                        Interlocked.Decrement(ref _currentCacheSize);
                    }
                }
            }
            finally
            {
                CacheLock.ExitWriteLock();
            }
        });
    }

    private static void MoveToMostRecentlyUsed(string uri)
    {
        CacheLock.EnterWriteLock();
        try
        {
            AccessOrder.Remove(uri);
            AccessOrder.AddLast(uri);
        }
        finally
        {
            CacheLock.ExitWriteLock();
        }
    }
}

public class ImageRefCount
{
    public Bitmap? Image { get; init; }
    public int RefCount;
}

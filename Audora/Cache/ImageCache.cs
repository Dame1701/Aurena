using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using System.Threading;

namespace Audora.Cache;

public static class ImageCache
{
    private static readonly Dictionary<string, ReferencedImage> ImageCacheStore = new();
    private static readonly ReaderWriterLockSlim CacheLock = new();
    private static Timer _evictionTimer = new(RemoveUnusedEntries, null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);

    public static Bitmap? AddImageToCache(string uri)
    {
        CacheLock.EnterReadLock();
        try
        {
            if (ImageCacheStore.TryGetValue(uri, out var referencedImage))
            {
                Interlocked.Increment(ref referencedImage.ReferenceCount);
                return referencedImage.Image;
            }
        }
        finally
        {
            CacheLock.ExitReadLock();
        }
        
        CacheLock.EnterWriteLock();
        try
        {
            if (!ImageCacheStore.TryGetValue(uri, out var referencedImage))
            {
                if (File.Exists(uri))
                {
                    using var stream = File.OpenRead(uri);
                    var image = new Bitmap(stream);
                    ImageCacheStore[uri] = new ReferencedImage(image);
                    return image;
                }
            }
            else
            {
                Interlocked.Increment(ref referencedImage.ReferenceCount);
                return referencedImage.Image;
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
            if (ImageCacheStore.TryGetValue(path, out var referencedImage))
            {
                Interlocked.Decrement(ref referencedImage.ReferenceCount);
            }
        }
        finally
        {
            CacheLock.ExitWriteLock();
        }
    }

    private static void RemoveUnusedEntries(object? state)
    {
        CacheLock.EnterWriteLock();

        try
        {
            _evictionTimer.Dispose();
            bool clearedCache = false;
            
            var keys = ImageCacheStore.Keys.ToArray();
            foreach (var key in keys)
            {
                var referencedImage = ImageCacheStore[key];
                if (referencedImage.ReferenceCount > 0)
                {
                    continue;
                }

                clearedCache = true;
                ImageCacheStore.Remove(key);
                referencedImage.Image.Dispose();
            }

            if (clearedCache)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
        finally
        {
            CacheLock.ExitWriteLock();
            _evictionTimer = new Timer(RemoveUnusedEntries, null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
        }
    }
    
    private class ReferencedImage(Bitmap image)
    {
        public Bitmap Image { get; } = image;
        public int ReferenceCount = 1;
    }
}


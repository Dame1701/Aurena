using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using System.Threading;

namespace Audora.Cache;

public static class ImageCache
{
    private const int MaxCacheSize = 200;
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
                if (imageRefCount.RefCount > 0)
                {
                    Interlocked.Decrement(ref imageRefCount.RefCount);
                }
            }
            
            if (ImageCacheStore.Count > MaxCacheSize)
            {
                var itemsToDelete = ImageCacheStore
                    .Where(x => 
                        x.Value.RefCount == 0 && 
                        DateTimeOffset.Now - x.Value.TimeCreated > TimeSpan.FromSeconds(10))
                    .ToArray();

                if (itemsToDelete.Length > 0)
                {
                    for (var a = 0; a < itemsToDelete.Length; a++)
                    {
                        itemsToDelete[a].Value.Image?.Dispose();
                        itemsToDelete[a].Value.Image = null;

                        ImageCacheStore.Remove(itemsToDelete[a].Key);
                        GC.Collect();
                    }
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
    public DateTimeOffset TimeCreated { get; set; } = DateTimeOffset.Now;
}
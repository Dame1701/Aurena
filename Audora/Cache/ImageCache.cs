using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Media.Imaging;
using System.Threading;

namespace Audora.Cache;

public static class ImageCache
{
    private static readonly Dictionary<string, ImageRefCount> ImageCacheStore = new();
    private static readonly LinkedList<string> AccessOrder = []; 
    private static readonly ReaderWriterLockSlim CacheLock = new();
    private const int MaxCacheSize = 10;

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
        catch (Exception ex)
        {
            Console.WriteLine(ex);
        }
        finally
        {
            CacheLock.ExitUpgradeableReadLock();
        }

        CacheLock.EnterWriteLock();
        try
        {
            if (!ImageCacheStore.TryGetValue(uri, out var imageRefCount))
            {
                if (File.Exists(uri))
                {
                    using var stream = File.OpenRead(uri);
                    var image = new Bitmap(stream);

                    EnsureCacheLimit();

                    ImageCacheStore[uri] = new ImageRefCount { Image = image, RefCount = 1 };
                    AccessOrder.AddLast(uri);
                    return image;
                }
            }
            else
            {
                Interlocked.Increment(ref imageRefCount.RefCount);
                MoveToMostRecentlyUsed(uri);
                return imageRefCount.Image;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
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

    private static void EnsureCacheLimit()
    {
        while (ImageCacheStore.Count >= MaxCacheSize)
        {
            if (AccessOrder.Count > 0)
            {
                var oldestUri = AccessOrder.First?.Value;
                AccessOrder.RemoveFirst();

                if (oldestUri is not null)
                {
                    if (ImageCacheStore.TryGetValue(oldestUri, out var imageRefCount) && imageRefCount.RefCount == 0)
                    {
                        imageRefCount.Image?.Dispose();
                        ImageCacheStore.Remove(oldestUri);
                    }
                }
            }
        }
    }

    private static void MoveToMostRecentlyUsed(string uri)
    {
        AccessOrder.Remove(uri);
        AccessOrder.AddLast(uri);
    }
}

public class ImageRefCount
{
    public Bitmap? Image { get; init; }
    public int RefCount;
}
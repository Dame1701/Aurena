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
    
    private static readonly Timer EvictionTimer = 
        new(RemoveUnusedEntries, null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);

    public static Bitmap? AddImageToCache(string uri)
    {
        CacheLock.EnterUpgradeableReadLock(); // Start with an upgradeable read lock
        try
        {
            if (ImageCacheStore.TryGetValue(uri, out var referencedImage))
            {
                referencedImage.IncrementReferences();
                return referencedImage.Image;
            }
            
            CacheLock.EnterWriteLock();
            try
            {
                if (!ImageCacheStore.TryGetValue(uri, out referencedImage))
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
                    referencedImage.IncrementReferences();
                    return referencedImage.Image;
                }
            }
            finally
            {
                CacheLock.ExitWriteLock();
            }
        }
        finally
        {
            CacheLock.ExitUpgradeableReadLock();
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
                referencedImage.DecrementReferences();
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
            EvictionTimer.Change(Timeout.Infinite, Timeout.Infinite);
            var clearedCache = false;
            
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
                referencedImage.Dispose();
            }

            if (clearedCache)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
        }
        finally
        {  
            EvictionTimer.Change(TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
            CacheLock.ExitWriteLock();
        }
    }
    
    private class ReferencedImage(Bitmap image) : IDisposable
    {
        public Bitmap Image { get; } = image;

        private int _referenceCount = 1;
        
        public int ReferenceCount => _referenceCount;

        public void IncrementReferences() => Interlocked.Increment(ref _referenceCount);
        public void DecrementReferences() => Interlocked.Decrement(ref _referenceCount);
        
        public void Dispose()
        {
            Image.Dispose();
        }
    }
}


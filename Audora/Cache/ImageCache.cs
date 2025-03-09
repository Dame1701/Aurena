using System;
using System.IO;
using System.Linq;
using System.Runtime.Caching;
using Avalonia.Media.Imaging;

namespace Audora.Cache
{
    public static class ImageCache
    {
        private static readonly MemoryCache Cache = MemoryCache.Default;
        private static readonly CacheItemPolicy CachePolicy = new()
        {
            SlidingExpiration = TimeSpan.FromMinutes(1)
        };
        private static readonly int MaxCacheSize = 200;

        public static Bitmap? AddImageToCache(string uri)
        {
            if (Cache.Contains(uri))
            {
                return Cache.Get(uri) as Bitmap;
            }

            if (File.Exists(uri))
            {
                using var stream = File.OpenRead(uri);
                var image = new Bitmap(stream);

                EnsureCacheLimit();

                Cache.Set(uri, image, CachePolicy);
                return image;
            }

            return null;
        }

        public static void RemoveImageFromCache(string uri)
        {
            if (Cache.Contains(uri))
            {
                var image = Cache.Remove(uri) as Bitmap;
                image?.Dispose(); // Ensure unmanaged resources are freed
            }
        }

        private static void EnsureCacheLimit()
        {
            while (Cache.GetCount() >= MaxCacheSize)
            {
                // Select a key to evict (MemoryCache handles eviction automatically, but this ensures proactive control)
                var oldestItem = Cache.Select(item => item.Key).FirstOrDefault();
                if (oldestItem is not null)
                {
                    RemoveImageFromCache(oldestItem);
                }
            }
        }
    }
}
// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.Caching.Memory;

namespace MusicPlayer.Infrastructure.Cache;

public class Cache<T>(int capacity)
    where T : class
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions
    {
        SizeLimit = capacity 
    });
    
    public void Add(string key, T item)
    {
        var cacheOptions = new MemoryCacheEntryOptions()
            .SetSize(1)
            .SetPriority(CacheItemPriority.Low)
            .SetAbsoluteExpiration(TimeSpan.FromMinutes(5))
            .RegisterPostEvictionCallback((_, evictedValue, _, _) =>
            {
                if (evictedValue is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            });

        _cache.Set(key, item, cacheOptions);
    }

    public T? Get(string key)
    {
        return _cache.TryGetValue(key, out T? item) ? item : null;
    }
}
using Microsoft.Extensions.Caching.Memory;

namespace MusicPlayer.Infrastructure.Cache;

public class Cache<T>(int capacity)
    where T : class
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions
    {
        SizeLimit = capacity // Limits total number of items
    });

    // Limits total number of items
    public void Add(string key, T item)
    {
        var cacheOptions = new MemoryCacheEntryOptions()
            .SetSize(1) // Each entry counts as '1' towards the limit
            .SetPriority(CacheItemPriority.Low) // Allow eviction if needed
            .SetSlidingExpiration(TimeSpan.FromMinutes(10)); // Optional expiration policy

        _cache.Set(key, item, cacheOptions);
    }

    public T? Get(string key)
    {
        return _cache.TryGetValue(key, out T? item) ? item : null;
    }
}
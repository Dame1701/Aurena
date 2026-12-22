// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Artwork;

// A keyed cache whose entries are pinned while somebody holds them and evicted least-recently-used
// once nobody does. It owns the bookkeeping only: it never disposes a value, it hands back the ones
// that left the cache so the caller can dispose them outside its own lock. Not thread-safe; the
// caller serialises access.
internal sealed class RefCountedLruCache<TKey, TValue>(int capacity)
    where TKey : notnull
    where TValue : class
{
    private readonly Dictionary<TKey, Entry> _entries = new();

    // Monotonic access stamp for LRU ordering.
    private long _accessSeq;

    public int Count => _entries.Count;

    public bool TryPeek(TKey key, out TValue value)
    {
        if (_entries.TryGetValue(key, out var entry))
        {
            value = entry.Value;
            return true;
        }

        value = null!;
        return false;
    }

    public bool TryAcquire(TKey key, out TValue value)
    {
        if (_entries.TryGetValue(key, out var entry))
        {
            entry.References++;
            Touch(entry);
            value = entry.Value;
            return true;
        }

        value = null!;
        return false;
    }

    public void Release(TKey key)
    {
        if (_entries.TryGetValue(key, out var entry) && entry.References > 0)
        {
            entry.References--;
        }
    }

    // Inserts a new entry held by `references` holders and returns the values evicted to make room.
    public List<TValue> Add(TKey key, TValue value, int references)
    {
        var entry = new Entry(value, references);
        Touch(entry);
        _entries.Add(key, entry);
        return EvictToCapacity();
    }

    // Swaps the value under `key`. The holders of the old value carry over to the new entry, because
    // their later Release(key) lands on whichever entry is current. The old value is returned for
    // disposal only if nobody holds it; a held one is left to its holders, who may still be drawing it.
    public List<TValue> Replace(TKey key, TValue value)
    {
        var inherited = 0;
        List<TValue> toDispose = [];
        if (_entries.Remove(key, out var old))
        {
            inherited = old.References;
            if (inherited == 0)
            {
                toDispose.Add(old.Value);
            }
        }

        var entry = new Entry(value, inherited);
        Touch(entry);
        _entries[key] = entry;
        toDispose.AddRange(EvictToCapacity());
        return toDispose;
    }

    public List<TValue> RemoveUnreferenced()
    {
        var removed = new List<TValue>();
        foreach (var (key, entry) in _entries.ToList())
        {
            if (entry.References == 0 && _entries.Remove(key))
            {
                removed.Add(entry.Value);
            }
        }

        return removed;
    }

    private void Touch(Entry entry) => entry.LastAccess = ++_accessSeq;

    // Held entries are never evicted, so the cache may sit above capacity while everything is in use.
    private List<TValue> EvictToCapacity()
    {
        var evicted = new List<TValue>();
        while (_entries.Count > capacity)
        {
            TKey? oldestKey = default;
            Entry? oldest = null;
            foreach (var (key, entry) in _entries)
            {
                if (entry.References == 0 && (oldest is null || entry.LastAccess < oldest.LastAccess))
                {
                    oldest = entry;
                    oldestKey = key;
                }
            }

            if (oldest is null)
            {
                break;
            }

            _entries.Remove(oldestKey!);
            evicted.Add(oldest.Value);
        }

        return evicted;
    }

    private sealed class Entry(TValue value, int references)
    {
        public TValue Value { get; } = value;

        public int References { get; set; } = references;

        public long LastAccess { get; set; }
    }
}

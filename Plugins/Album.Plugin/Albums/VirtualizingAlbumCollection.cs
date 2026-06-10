// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using Audora.Core.TypedIds;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

// Backs the album grid as a data-virtualizing ItemsSource: it holds the full ordered list of cheap
// Album summaries but materializes an AlbumGridItemViewModel only when ItemsRepeater asks for that
// index, and caps how many VMs stay resident with an LRU cache. At large library sizes this keeps
// the VM count bounded (~viewport + cache) instead of one VM per album.
//
// Why IList + INotifyCollectionChanged (both non-generic): ItemsRepeater wraps the source in
// ItemsSourceView, which stores an IList as-is (no copy) and reads it purely by Count + indexer for
// the realized range — and THROWS if a source raises INotifyCollectionChanged without IList. The
// repeater/layout stack only ever reads NewItems/OldItems.Count (never the item objects), so change
// notifications carry count-sized placeholder lists and never force a VM to be created.
internal sealed class VirtualizingAlbumCollection : IList, INotifyCollectionChanged, INotifyPropertyChanged
{
    // Generous relative to the realized set (tens), so a visible VM is effectively never evicted;
    // the cache only sheds VMs for albums scrolled far out of view.
    private const int MaxCachedViewModels = 512;

    private readonly Dictionary<AlbumId, CacheEntry> _cache = new();
    private readonly Func<Models.Album, AlbumGridItemViewModel> _factory;
    private readonly Dictionary<AlbumId, int> _indexById = new();
    private readonly List<Models.Album> _order = [];
    private long _accessSeq;

    public VirtualizingAlbumCollection(Func<Models.Album, AlbumGridItemViewModel> factory)
    {
        _factory = factory;
    }

    // The ordered models, exposed so callers can sort/inspect without materializing any VMs.
    public IReadOnlyList<Models.Album> Items => _order;

    public int Count => _order.Count;
    public bool IsReadOnly => true;
    public bool IsFixedSize => false;
    public bool IsSynchronized => false;
    public object SyncRoot => this;

    public object? this[int index]
    {
        get => GetOrCreate(_order[index]);
        set => throw new NotSupportedException();
    }

    public int IndexOf(object? value)
    {
        return value is AlbumGridItemViewModel vm && _indexById.TryGetValue(vm.Album.Id, out var index)
            ? index
            : -1;
    }

    public bool Contains(object? value)
    {
        return IndexOf(value) >= 0;
    }

    public IEnumerator GetEnumerator()
    {
        // Lazy: only materializes a VM per step, and only if something actually enumerates (the
        // repeater path never does — it reads by index).
        for (var i = 0; i < _order.Count; i++)
        {
            yield return GetOrCreate(_order[i]);
        }
    }

    public void CopyTo(Array array, int index)
    {
        for (var i = 0; i < _order.Count; i++)
        {
            array.SetValue(GetOrCreate(_order[i]), index + i);
        }
    }

    // Mutating IList surface is unused: the collection is driven through the typed methods below.
    public int Add(object? value)
    {
        throw new NotSupportedException();
    }

    public void Insert(int index, object? value)
    {
        throw new NotSupportedException();
    }

    public void Remove(object? value)
    {
        throw new NotSupportedException();
    }

    public void RemoveAt(int index)
    {
        throw new NotSupportedException();
    }

    public void Clear()
    {
        throw new NotSupportedException();
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    // Replaces the whole list (initial load's first batch, or a search result set). Drops the VM
    // cache so stale VMs don't linger; visible items are cheaply re-realized.
    public void ResetTo(IReadOnlyList<Models.Album> albums)
    {
        _order.Clear();
        _indexById.Clear();
        _cache.Clear();

        foreach (var album in albums)
        {
            if (_indexById.ContainsKey(album.Id))
            {
                continue;
            }

            _indexById[album.Id] = _order.Count;
            _order.Add(album);
        }

        RaiseReset();
    }

    // Appends a streamed load batch without disturbing already-realized items or scroll position.
    // De-duplicates against what is already present so overlapping loads can't double-add.
    public void AppendRange(IReadOnlyList<Models.Album> albums)
    {
        var startIndex = _order.Count;
        var added = 0;
        foreach (var album in albums)
        {
            if (_indexById.ContainsKey(album.Id))
            {
                continue;
            }

            _indexById[album.Id] = _order.Count;
            _order.Add(album);
            added++;
        }

        if (added == 0)
        {
            return;
        }

        RaiseAdd(startIndex, added);
        RaiseCountChanged();
    }

    // Inserts a new album or refreshes an existing one in place. An existing album keeps its cached
    // VM (its Album setter raises the property changes the realized container is bound to), so no
    // collection-change notification is needed for the update case. Returns true when the album was
    // newly added, so the caller can re-sort.
    public bool Upsert(Models.Album album)
    {
        if (_indexById.TryGetValue(album.Id, out var index))
        {
            _order[index] = album;
            if (_cache.TryGetValue(album.Id, out var entry))
            {
                entry.ViewModel.Album = album;
            }

            return false;
        }

        var newIndex = _order.Count;
        _order.Add(album);
        _indexById[album.Id] = newIndex;
        RaiseAdd(newIndex, 1);
        RaiseCountChanged();
        return true;
    }

    public void Remove(AlbumId id)
    {
        if (!_indexById.TryGetValue(id, out var index))
        {
            return;
        }

        _order.RemoveAt(index);
        _indexById.Remove(id);
        _cache.Remove(id);

        for (var i = index; i < _order.Count; i++)
        {
            _indexById[_order[i].Id] = i;
        }

        RaiseRemove(index);
        RaiseCountChanged();
    }

    // Reorders to a new ordering of the same set. Uses a Reset (re-realizes only visible items) for
    // robustness; the VM cache is keyed by AlbumId so it survives the reorder untouched. Scroll
    // returns to the top, which is acceptable for an explicit sort. (A future refinement could emit
    // per-item Move notifications instead, to preserve scroll position across a sort.)
    public void Reorder(IReadOnlyList<Models.Album> newOrder)
    {
        if (newOrder.Count != _order.Count)
        {
            return;
        }

        _order.Clear();
        _indexById.Clear();
        for (var i = 0; i < newOrder.Count; i++)
        {
            _order.Add(newOrder[i]);
            _indexById[newOrder[i].Id] = i;
        }

        RaiseReset();
    }

    public AlbumGridItemViewModel? TryGetCachedViewModel(AlbumId id)
    {
        return _cache.TryGetValue(id, out var entry) ? entry.ViewModel : null;
    }

    private AlbumGridItemViewModel GetOrCreate(Models.Album album)
    {
        if (_cache.TryGetValue(album.Id, out var entry))
        {
            entry.LastAccess = ++_accessSeq;
            return entry.ViewModel;
        }

        var viewModel = _factory(album);
        _cache[album.Id] = new CacheEntry(viewModel, ++_accessSeq);
        EvictIfOverCapacity();
        return viewModel;
    }

    private void EvictIfOverCapacity()
    {
        while (_cache.Count > MaxCachedViewModels)
        {
            AlbumId oldestKey = default;
            var oldestAccess = long.MaxValue;
            foreach (var (key, entry) in _cache)
            {
                if (entry.LastAccess < oldestAccess)
                {
                    oldestAccess = entry.LastAccess;
                    oldestKey = key;
                }
            }

            _cache.Remove(oldestKey);
        }
    }

    private void RaiseReset()
    {
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        RaiseCountChanged();
    }

    // ItemsRepeater reads only NewItems.Count, so a count-sized placeholder array avoids
    // materializing the appended VMs.
    private void RaiseAdd(int startIndex, int count)
    {
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
            NotifyCollectionChangedAction.Add, new object[count], startIndex));
    }

    private void RaiseRemove(int index)
    {
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
            NotifyCollectionChangedAction.Remove, new object?[1], index));
    }

    private void RaiseCountChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }

    private sealed class CacheEntry(AlbumGridItemViewModel viewModel, long lastAccess)
    {
        public AlbumGridItemViewModel ViewModel { get; } = viewModel;
        public long LastAccess { get; set; } = lastAccess;
    }
}
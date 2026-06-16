// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Aurena.UI.Common;

// Data-virtualizing ItemsSource for an ItemsRepeater/ListBox: it holds the full ordered list of cheap
// TModel summaries but materializes a TViewModel only when the control asks for that index, and caps
// how many view models stay resident with an LRU cache. At large collection sizes this keeps the VM
// count bounded (~viewport + cache) instead of one VM per item.
//
// Why IList + INotifyCollectionChanged (both non-generic): ItemsRepeater wraps the source in
// ItemsSourceView, which stores an IList as-is (no copy) and reads it purely by Count + indexer for
// the realized range — and THROWS if a source raises INotifyCollectionChanged without IList. The
// repeater/layout stack only ever reads NewItems/OldItems.Count (never the item objects), so change
// notifications carry count-sized placeholder lists and never force a VM to be created.
public sealed class VirtualizingItemsSource<TModel, TViewModel, TKey>
    : IList, INotifyCollectionChanged, INotifyPropertyChanged
    where TKey : notnull
    where TViewModel : class
{
    // Generous relative to the realized set (tens), so a visible VM is effectively never evicted;
    // the cache only sheds VMs for items scrolled far out of view.
    private const int MaxCachedViewModels = 512;

    private readonly Dictionary<TKey, CacheEntry> _cache = new();
    private readonly Func<TModel, TViewModel> _factory;
    private readonly Func<TModel, TKey> _keySelector;
    private readonly Action<TViewModel, TModel>? _updateModel;
    private readonly Dictionary<TKey, int> _indexByKey = new();
    private readonly List<TModel> _order = [];

    // Reverse lookup so IndexOf(viewModel) can resolve a realized VM back to its key without the
    // caller having to supply a VM->key selector (the model->key selector covers everything else).
    private readonly Dictionary<TViewModel, TKey> _viewModelKeys = new();
    private long _accessSeq;

    public VirtualizingItemsSource(
        Func<TModel, TViewModel> factory,
        Func<TModel, TKey> keySelector,
        Action<TViewModel, TModel>? updateModel = null)
    {
        _factory = factory;
        _keySelector = keySelector;
        _updateModel = updateModel;
    }

    // The ordered models, exposed so callers can sort/inspect without materializing any VMs.
    public IReadOnlyList<TModel> Items => _order;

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
        return value is TViewModel vm && _viewModelKeys.TryGetValue(vm, out var key)
               && _indexByKey.TryGetValue(key, out var index)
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
    public void ResetTo(IReadOnlyList<TModel> models)
    {
        _order.Clear();
        _indexByKey.Clear();
        _cache.Clear();
        _viewModelKeys.Clear();

        foreach (var model in models)
        {
            var key = _keySelector(model);
            if (_indexByKey.ContainsKey(key))
            {
                continue;
            }

            _indexByKey[key] = _order.Count;
            _order.Add(model);
        }

        RaiseReset();
    }

    // Appends a streamed load batch without disturbing already-realized items or scroll position.
    // De-duplicates against what is already present so overlapping loads can't double-add.
    public void AppendRange(IReadOnlyList<TModel> models)
    {
        var startIndex = _order.Count;
        var added = 0;
        foreach (var model in models)
        {
            var key = _keySelector(model);
            if (_indexByKey.ContainsKey(key))
            {
                continue;
            }

            _indexByKey[key] = _order.Count;
            _order.Add(model);
            added++;
        }

        if (added == 0)
        {
            return;
        }

        RaiseAdd(startIndex, added);
        RaiseCountChanged();
    }

    // Inserts a new model or refreshes an existing one in place. An existing model keeps its cached
    // VM and is refreshed via the updateModel delegate (whose property changes the realized container
    // is bound to), so no collection-change notification is needed for the update case. Returns true
    // when the model was newly added, so the caller can re-sort.
    public bool Upsert(TModel model)
    {
        var key = _keySelector(model);
        if (_indexByKey.TryGetValue(key, out var index))
        {
            _order[index] = model;
            if (_cache.TryGetValue(key, out var entry))
            {
                _updateModel?.Invoke(entry.ViewModel, model);
            }

            return false;
        }

        var newIndex = _order.Count;
        _order.Add(model);
        _indexByKey[key] = newIndex;
        RaiseAdd(newIndex, 1);
        RaiseCountChanged();
        return true;
    }

    public void Remove(TKey key)
    {
        if (!_indexByKey.TryGetValue(key, out var index))
        {
            return;
        }

        _order.RemoveAt(index);
        _indexByKey.Remove(key);
        if (_cache.Remove(key, out var removed))
        {
            _viewModelKeys.Remove(removed.ViewModel);
        }

        for (var i = index; i < _order.Count; i++)
        {
            _indexByKey[_keySelector(_order[i])] = i;
        }

        RaiseRemove(index);
        RaiseCountChanged();
    }

    // Reorders to a new ordering of the same set. Uses a Reset (re-realizes only visible items) for
    // robustness; the VM cache is keyed by TKey so it survives the reorder untouched. Scroll returns
    // to the top, which is acceptable for an explicit sort. (A future refinement could emit per-item
    // Move notifications instead, to preserve scroll position across a sort.)
    public void Reorder(IReadOnlyList<TModel> newOrder)
    {
        if (newOrder.Count != _order.Count)
        {
            return;
        }

        _order.Clear();
        _indexByKey.Clear();
        for (var i = 0; i < newOrder.Count; i++)
        {
            _order.Add(newOrder[i]);
            _indexByKey[_keySelector(newOrder[i])] = i;
        }

        RaiseReset();
    }

    public TViewModel? TryGetCachedViewModel(TKey key)
    {
        return _cache.TryGetValue(key, out var entry) ? entry.ViewModel : null;
    }

    private TViewModel GetOrCreate(TModel model)
    {
        var key = _keySelector(model);
        if (_cache.TryGetValue(key, out var entry))
        {
            entry.LastAccess = ++_accessSeq;
            return entry.ViewModel;
        }

        var viewModel = _factory(model);
        _cache[key] = new CacheEntry(viewModel, ++_accessSeq);
        _viewModelKeys[viewModel] = key;
        EvictIfOverCapacity();
        return viewModel;
    }

    private void EvictIfOverCapacity()
    {
        while (_cache.Count > MaxCachedViewModels)
        {
            TKey? oldestKey = default;
            var oldestAccess = long.MaxValue;
            foreach (var (key, entry) in _cache)
            {
                if (entry.LastAccess < oldestAccess)
                {
                    oldestAccess = entry.LastAccess;
                    oldestKey = key;
                }
            }

            if (oldestKey is null)
            {
                return;
            }

            if (_cache.Remove(oldestKey, out var evicted))
            {
                _viewModelKeys.Remove(evicted.ViewModel);
            }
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

    private sealed class CacheEntry(TViewModel viewModel, long lastAccess)
    {
        public TViewModel ViewModel { get; } = viewModel;
        public long LastAccess { get; set; } = lastAccess;
    }
}

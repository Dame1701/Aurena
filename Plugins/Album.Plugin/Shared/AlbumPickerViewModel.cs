// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Linq;
using Album.Plugin.Data.Repository;
using Album.Plugin.Search;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;
using ReactiveUI.Avalonia;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Shared;

internal sealed class AlbumPickerViewModel : ReactiveObject
{
    private readonly bool _allowMultiSelect;
    private readonly IAlbumArtworkCacheService _artworkCache;
    private readonly AlbumId? _excludeId;
    private readonly int _maxSelections;
    private readonly IServiceScopeFactory? _scopeFactory;
    private readonly ISearchService? _searchService;
    private readonly HashSet<AlbumId> _selectedIds = [];
    private AlbumPickerItem? _selectedResult;

    public AlbumPickerViewModel(
        IAlbumArtworkCacheService artworkCache,
        ISearchService? searchService = null,
        IServiceScopeFactory? scopeFactory = null,
        AlbumId? excludeId = null,
        bool allowMultiSelect = false,
        int maxSelections = 0)
    {
        _artworkCache = artworkCache;
        _searchService = searchService;
        _scopeFactory = scopeFactory;
        _excludeId = excludeId;
        _allowMultiSelect = allowMultiSelect;
        _maxSelections = maxSelections;

        var canSelect = allowMultiSelect
            ? this.WhenAnyValue(x => x.SelectedCount).Select(c => c > 0)
            : this.WhenAnyValue(x => x.SelectedResult).Select(r => r is not null);

        SelectCommand = ReactiveCommand.Create(() => { }, canSelect);
        CancelCommand = ReactiveCommand.Create(() => { });

        if (searchService is not null && scopeFactory is not null)
        {
            this.WhenAnyValue(x => x.SearchText)
                .Throttle(TimeSpan.FromMilliseconds(300))
                .SelectMany(text => Observable.FromAsync(() => SearchAsync(text)))
                .ObserveOn(AvaloniaScheduler.Instance)
                .Subscribe(results =>
                {
                    Results.Clear();
                    foreach (var item in results)
                    {
                        Results.Add(item);
                    }

                    IsLoading = false;
                });
        }
        else
        {
            IsLoading = false;
        }
    }

    public bool IsLoading
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public string SearchText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ObservableCollection<AlbumPickerItemViewModel> Results { get; } = [];

    public AlbumPickerItem? SelectedResult
    {
        get => _selectedResult;
        set
        {
            var old = _selectedResult;
            this.RaiseAndSetIfChanged(ref _selectedResult, value);
            Results.FirstOrDefault(r => r.Item.Id == old?.Id)?.NotifySelectionChanged();
            Results.FirstOrDefault(r => r.Item.Id == value?.Id)?.NotifySelectionChanged();
        }
    }

    public int SelectedCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string SelectedCountLabel => SelectedCount switch
    {
        0 => "No albums selected",
        1 => "1 album selected",
        _ => $"{SelectedCount} albums selected"
    };

    public IReadOnlyList<AlbumId> SelectedIds => [.. _selectedIds];

    public bool IsAtLimit => _maxSelections > 0 && SelectedCount >= _maxSelections;

    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelCommand { get; }

    internal void Select(AlbumPickerItemViewModel itemVm)
    {
        if (_allowMultiSelect)
        {
            var wasAtLimit = IsAtLimit;
            if (!_selectedIds.Remove(itemVm.Item.Id))
            {
                if (IsAtLimit)
                {
                    return;
                }

                _selectedIds.Add(itemVm.Item.Id);
            }

            SelectedCount = _selectedIds.Count;
            this.RaisePropertyChanged(nameof(SelectedCountLabel));
            this.RaisePropertyChanged(nameof(IsAtLimit));

            if (wasAtLimit != IsAtLimit)
            {
                foreach (var result in Results)
                {
                    result.NotifySelectionChanged();
                }
            }
            else
            {
                itemVm.NotifySelectionChanged();
            }

            return;
        }

        SelectedResult = itemVm.Item;
    }

    public bool IsSelectedId(AlbumId id)
    {
        return _allowMultiSelect ? _selectedIds.Contains(id) : _selectedResult?.Id == id;
    }

    public void SetResults(IEnumerable<Models.Album> albums)
    {
        Results.Clear();
        foreach (var album in albums)
        {
            Results.Add(ToItemViewModel(album));
        }

        IsLoading = false;
    }

    public void UpdateResult(Models.Album album)
    {
        for (var i = 0; i < Results.Count; i++)
        {
            if (Results[i].Item.Id != album.Id)
            {
                continue;
            }

            Results[i] = ToItemViewModel(album);
            return;
        }
    }

    public void RemoveResult(AlbumId albumId)
    {
        var item = Results.FirstOrDefault(r => r.Item.Id == albumId);
        if (item is not null)
        {
            Results.Remove(item);
        }
    }

    public void ClearResults()
    {
        Results.Clear();
        SelectedResult = null;
    }

    private AlbumPickerItemViewModel ToItemViewModel(Models.Album album)
    {
        return new AlbumPickerItemViewModel(new AlbumPickerItem(
            album.Id, album.Name, album.Artist, (int)album.Year,
            new AlbumIdAndService(_artworkCache, album.Id)), this);
    }

    private async Task<List<AlbumPickerItemViewModel>> SearchAsync(string? text)
    {
        using var scope = _scopeFactory!.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

        if (string.IsNullOrWhiteSpace(text))
        {
            var all = await repo.GetAllAlbumsAsync();
            return all
                .Where(a => a.Id != _excludeId)
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .Select(ToItemViewModel)
                .ToList();
        }

        if (text.Length < 2)
        {
            return [];
        }

        var ids = _searchService!.SearchAlbums(text);
        if (ids.Count == 0)
        {
            return [];
        }

        var results = new List<AlbumPickerItemViewModel>();
        foreach (var id in ids)
        {
            if (id == _excludeId)
            {
                continue;
            }

            var album = await repo.GetAlbumByIdAsync(id);
            if (album is not null)
            {
                results.Add(ToItemViewModel(album));
            }
        }

        return results;
    }
}
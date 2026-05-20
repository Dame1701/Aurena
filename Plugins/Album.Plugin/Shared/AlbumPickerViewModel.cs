// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Linq;
using Album.Plugin.Data.Repository;
using Album.Plugin.Search;
using Audora.Core.TypedIds;
using Audora.UI;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;
using ReactiveUI.Avalonia;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Shared;

public sealed class AlbumPickerViewModel : ReactiveObject
{
    private readonly IAlbumArtworkCacheService _artworkCache;
    private readonly AlbumId? _excludeId;
    private readonly IServiceScopeFactory? _scopeFactory;
    private readonly ISearchService? _searchService;
    private AlbumPickerItem? _selectedResult;

    public AlbumPickerViewModel(
        IAlbumArtworkCacheService artworkCache,
        ISearchService? searchService = null,
        IServiceScopeFactory? scopeFactory = null,
        AlbumId? excludeId = null)
    {
        _artworkCache = artworkCache;
        _searchService = searchService;
        _scopeFactory = scopeFactory;
        _excludeId = excludeId;

        SelectCommand = ReactiveCommand.Create(
            () => { },
            this.WhenAnyValue(x => x.SelectedResult).Select(r => r is not null));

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
                });
        }
    }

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

    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelCommand { get; }

    internal void Select(AlbumPickerItemViewModel itemVm)
    {
        SelectedResult = itemVm.Item;
    }

    public void SetResults(IEnumerable<Models.Album> albums)
    {
        Results.Clear();
        foreach (var album in albums)
        {
            Results.Add(ToItemViewModel(album));
        }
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
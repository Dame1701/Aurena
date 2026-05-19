// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Linq;
using Album.Plugin.Data.Repository;
using Album.Plugin.Search;
using Audora.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Album.Plugin.Tools.MergeAlbum;

public sealed class AlbumSearchViewModel : ReactiveObject
{
    private readonly AlbumId _excludeId;
    private readonly ISearchService _searchService;
    private readonly IServiceScopeFactory _scopeFactory;

    public AlbumSearchViewModel(ISearchService searchService, IServiceScopeFactory scopeFactory, AlbumId excludeId)
    {
        _searchService = searchService;
        _scopeFactory = scopeFactory;
        _excludeId = excludeId;

        SelectCommand = ReactiveCommand.Create(
            () => { },
            this.WhenAnyValue(x => x.SelectedResult).Select(r => r is not null));

        CancelCommand = ReactiveCommand.Create(() => { });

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

    public string SearchText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ObservableCollection<AlbumSearchResultItem> Results { get; } = [];

    public AlbumSearchResultItem? SelectedResult
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelCommand { get; }

    private async Task<List<AlbumSearchResultItem>> SearchAsync(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length < 2)
        {
            return [];
        }

        var ids = _searchService.SearchAlbums(text);
        if (ids.Count == 0)
        {
            return [];
        }

        var results = new List<AlbumSearchResultItem>();
        using var scope = _scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

        foreach (var id in ids.Take(20))
        {
            if (id == _excludeId)
            {
                continue;
            }

            var album = await repo.GetAlbumByIdAsync(id);
            if (album is not null)
            {
                results.Add(new AlbumSearchResultItem(album.Id, album.Name, album.Artist, (int)album.Year));
            }
        }

        return results;
    }
}

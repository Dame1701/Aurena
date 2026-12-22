// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Linq;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Search;
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Extensions;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tools.MergeAlbum;

// Picks up to maxSelections albums, other than excludeId, from a searchable grid of the library.
internal sealed class AlbumPickerViewModel : ViewModelBase
{
    private static readonly TimeSpan SearchDebounce = TimeSpan.FromMilliseconds(300);

    private readonly IAlbumArtworkCacheService _artworkCache;
    private readonly AlbumId _excludeId;
    private readonly ILogger _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IAlbumSearch _searchService;
    private readonly HashSet<AlbumId> _selectedIds = [];

    public AlbumPickerViewModel(
        IAlbumArtworkCacheService artworkCache,
        IAlbumSearch searchService,
        IServiceScopeFactory scopeFactory,
        AlbumId excludeId,
        int maxSelections,
        ILogger logger,
        IDispatcher? dispatcher = null) : base(dispatcher)
    {
        _artworkCache = artworkCache;
        _searchService = searchService;
        _scopeFactory = scopeFactory;
        _excludeId = excludeId;
        MaxSelections = maxSelections;
        _logger = logger;

        SelectCommand = ReactiveCommand.Create(() => { },
            this.WhenAnyValue(x => x.SelectedCount).Select(c => c > 0));
        CancelCommand = ReactiveCommand.Create(() => { });

        // Switch drops a search that a newer one has overtaken, so a slow earlier query can never overwrite
        // the results of the text the user has typed since.
        Disposables.Add(this.WhenAnyValue(x => x.SearchText)
            .Throttle(SearchDebounce)
            .Do(_ => OnUi(() => IsLoading = true))
            .Select(text => Observable.FromAsync(() => SearchAsync(text)))
            .Switch()
            .Subscribe(results => OnUi(() =>
            {
                Results.ReplaceWith(results);
                IsLoading = false;
            })));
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

    public int MaxSelections { get; }

    public bool IsAtLimit => MaxSelections > 0 && SelectedCount >= MaxSelections;

    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelCommand { get; }

    internal void Select(AlbumPickerItemViewModel itemVm)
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
    }

    public bool IsSelectedId(AlbumId id)
        => _selectedIds.Contains(id);

    private AlbumPickerItemViewModel ToItemViewModel(Models.Album album)
        => new(new AlbumPickerItem(
            album.Id, album.Name, album.Artist, (int)album.Year,
            new AlbumIdAndService(_artworkCache, album.Id)), this);

    // A failed search shows no results rather than ending the pipeline, so the next keystroke still searches.
    private async Task<List<AlbumPickerItemViewModel>> SearchAsync(string? text)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<IAlbumReader>();

            return string.IsNullOrWhiteSpace(text)
                ? await ListLibraryAsync(repo)
                : await FindAsync(repo, text);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Album picker search for '{SearchText}' failed", text);
            return [];
        }
    }

    // The whole library, listed by name. Only names, artists and years are shown, so the track-less summary
    // read is enough.
    private async Task<List<AlbumPickerItemViewModel>> ListLibraryAsync(IAlbumReader repo)
    {
        var items = new List<AlbumPickerItemViewModel>();
        await foreach (var album in repo.GetAllAlbumSummariesAsyncEnumerable(AlbumSortMode.Album, false))
        {
            if (album.Id != _excludeId)
            {
                items.Add(ToItemViewModel(album));
            }
        }

        return items;
    }

    private async Task<List<AlbumPickerItemViewModel>> FindAsync(IAlbumReader repo, string text)
    {
        if (text.Length < 2)
        {
            return [];
        }

        var ids = _searchService.SearchAlbums(text).Where(id => id != _excludeId).ToList();
        var albumsById = (await repo.GetAlbumsByIdsWithTracksAsync(ids)).ToDictionary(a => a.Id);

        return ids
            .Where(albumsById.ContainsKey)
            .Select(id => ToItemViewModel(albumsById[id]))
            .ToList();
    }
}

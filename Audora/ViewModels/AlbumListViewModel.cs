// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Services;
using Avalonia.Threading;
using DynamicData;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;

namespace Audora.ViewModels;

public class AlbumListViewModel : ReactiveObject
{
    private readonly string[] _articles = ["The ", "A ", "An "];

    private string _searchText = string.Empty;
    private readonly IMediaLibrary _mediaLibrary;
    private readonly IServiceProvider _serviceProvider;

    public AlbumListSortMode SortMode { get; set; } = AlbumListSortMode.Album;
    
    public ObservableCollection<AlbumViewModel> Albums { get; } = [];

    public string SearchText
    {
        get => _searchText;
        set => this.RaiseAndSetIfChanged(ref _searchText, value);
    }

    public string? SearchInfo { get; private set; }

    public ICommand ChangeSortModeCommand { get; }

    public ICommand ScanForMediaCommand { get; }
    
    public AlbumListViewModel(
        IMemoryMessageBus messageBus,
        IMediaLibrary mediaLibrary,
        IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
        _mediaLibrary = mediaLibrary;

        messageBus.Subscribe<AlbumsAddedEvent>(AlbumsAdded);
        messageBus.Subscribe<AlbumAddedEvent>(AlbumAdded);
        messageBus.Subscribe<AlbumUpdatedEvent>(AlbumUpdated);
        messageBus.Subscribe<AlbumRemovedEvent>(AlbumRemoved);
        
        messageBus.Subscribe<MediaEngineFileScannedEvent>(MediaFileScanned);
        messageBus.Subscribe<AlbumArtworkUpdatedEvent>(AlbumArtworkUpdated);

        ChangeSortModeCommand = ReactiveCommand.Create<AlbumListSortMode>(ApplySortMode);

        ScanForMediaCommand = ReactiveCommand.Create(ScanForMedia);

        this.WhenAnyValue(x => x.SearchText)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(PerformSearch);
    }

    public void GetAlbumsFromDb()
    {
        _mediaLibrary.GetAlbumsFromDb();
    }

    private void AlbumsAdded(AlbumsAddedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            Albums.AddRange(e.Albums.Select(a =>
            {
                var viewModel = _serviceProvider.GetRequiredService<AlbumViewModel>();
                viewModel.Album = a;
                return viewModel;
            }));

            ApplySortMode(SortMode);
        });
    }

    private void AlbumAdded(AlbumAddedEvent e)
    {
        var viewModel = _serviceProvider.GetRequiredService<AlbumViewModel>();
        viewModel.Album = e.Album;
        Albums.Add(viewModel);
        
        ApplySortMode(SortMode);
    }

    private void AlbumUpdated(AlbumUpdatedEvent e)
    {
        var existingAlbum = Albums.Single(x => x.Album.Id == e.Album.Id);
        existingAlbum.Album = e.Album;
    }
    
    private void AlbumRemoved(AlbumRemovedEvent e)
    {
        var existingAlbum = Albums.Single(x => x.Album.Id == e.AlbumId);
        Albums.Remove(existingAlbum);
    }

    private void MediaFileScanned(MediaEngineFileScannedEvent e)
    {
        SearchInfo = e.FilePath;
        this.RaisePropertyChanged(nameof(SearchInfo));
    }

    private void ApplySortMode(AlbumListSortMode sortMode)
    {
        switch (sortMode)
        {
            case AlbumListSortMode.Album:
                SortByAlbum();
                break;
            case AlbumListSortMode.Artist:
                SortByArtist();
                break;
            case AlbumListSortMode.Year:
                SortByYear();
                break;
            case AlbumListSortMode.DateAdded:
                SortByDateAdded();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(sortMode), sortMode, null);
        }
        
        SortMode = sortMode;
        this.RaisePropertyChanged(nameof(SortMode));
    }
    
    private void SortByAlbum()
    {
        var sortedAlbums = Albums
            .OrderBy(a =>
            {
                var name = a.Album.Name;
                var article =
                    _articles.FirstOrDefault(x => name.StartsWith(x, StringComparison.CurrentCultureIgnoreCase));
                return article != null ? name[article.Length..] : name;
            })
            .ThenBy(a => a.Album.Year)
            .ThenBy(a => a.Album.Disc)
            .ToList();

        UpdateAlbumList(sortedAlbums);
    }

    private void SortByArtist()
    {
        var sortedAlbums = Albums
            .OrderBy(a =>
            {
                var name = a.Album.Artist;
                var article =
                    _articles.FirstOrDefault(x => name.StartsWith(x, StringComparison.CurrentCultureIgnoreCase));
                return article != null ? name[article.Length..] : name;
            })
            .ThenBy(a => a.Album.Year)
            .ThenBy(a => a.Album.Disc)
            .ToList();

        UpdateAlbumList(sortedAlbums);
    }

    private void SortByDateAdded()
    {
    }

    private void SortByYear()
    {
        var sortedAlbums = Albums.OrderBy(a => a.Album.Year).ToList();
        UpdateAlbumList(sortedAlbums);
    }

    private void ScanForMedia()
    {
        _mediaLibrary.DirectoryPath = "/home/damien/Music";
        //_mediaLibrary.DirectoryPath = "/Users/damien/Music/Music/Media.localized/Music";
        _mediaLibrary.Scan();
    }

    private void UpdateAlbumList(List<AlbumViewModel> albums)
    {
        Albums.Clear();
        Albums.AddRange(albums);
        this.RaisePropertyChanged(nameof(Albums));
    }

    private void AlbumArtworkUpdated(AlbumArtworkUpdatedEvent e)
    {
        var albumToUpdate = Albums.FirstOrDefault(a => a.Album.Id == e.AlbumId);
        albumToUpdate?.ArtworkUpdated();
    }

    private void PerformSearch(string query)
    {
        Albums.Clear();
        _mediaLibrary.SearchAlbums(query);
    }
}
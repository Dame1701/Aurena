using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Linq;
using System.Threading;
using System.Windows.Input;
using Avalonia.Threading;
using DynamicData;
using Microsoft.Extensions.DependencyInjection;
using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Services;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class AlbumListViewModel : ReactiveObject
{
    private readonly string[] _articles = ["The ", "A ", "An "];

    private int _scrollOffset = 0;
    private string _searchText = string.Empty;
    private readonly IDispatcher _dispatcher;
    private readonly IMediaLibrary _mediaLibrary;
    private readonly IServiceProvider _serviceProvider;
    private readonly Lock _syncLock = new();
    
    public ObservableCollection<AlbumViewModel> Albums { get; } = [];
    
    public string SearchText
    {
        get => _searchText;
        set => this.RaiseAndSetIfChanged(ref _searchText, value);
    }

    public string? SearchInfo { get; private set; }

    public ICommand ArrangeByAlbumCommand { get; }

    public ICommand ArrangeByArtistCommand { get; }

    public ICommand ArrangeByYearCommand { get; }

    public ICommand ArrangeByNewestCommand { get; }
    
    public ICommand ScanForMediaCommand { get; }

    public int ScrollOffset
    {
        get => _scrollOffset;
        set => this.RaiseAndSetIfChanged(ref _scrollOffset, value);
    }
    
    public AlbumListViewModel(
        IDispatcher dispatcher,
        IMemoryMessageBus messageBus,
        IMediaLibrary mediaLibrary,
        IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
        
        _dispatcher = dispatcher;
        _mediaLibrary = mediaLibrary;

        messageBus.Subscribe<AlbumsAddedUpdatedEvent>(AlbumsAddedUpdated);
        messageBus.Subscribe<MediaFileScannedEvent>(MediaFileScanned);
        messageBus.Subscribe<AlbumArtworkUpdatedEvent>(AlbumArtworkUpdated);
        
        mediaLibrary.GetAlbumsFromDb();

        ArrangeByAlbumCommand = ReactiveCommand.Create(ArrangeByAlbum);
        ArrangeByArtistCommand = ReactiveCommand.Create(ArrangeByArtist);
        ArrangeByYearCommand = ReactiveCommand.Create(ArrangeByYear);
        ArrangeByNewestCommand = ReactiveCommand.Create(ArrangeByNewest);

        ScanForMediaCommand = ReactiveCommand.Create(ScanForMedia);

        this.WhenAnyValue(x => x.SearchText)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(PerformSearch);
    }

    private void AlbumsAddedUpdated(AlbumsAddedUpdatedEvent e)
    {
        if (e.Added)
        {
            _dispatcher.Post(() =>
            {
                lock (_syncLock)
                {
                    Albums.AddRange(e.Albums.Select(a =>
                    {
                        var viewModel = _serviceProvider.GetRequiredService<AlbumViewModel>();
                        viewModel.Album = a;
                        return viewModel;
                    }));
                }

                // TODO remember which sort and apply that
                ArrangeByArtist();
            });
        }
    }

    private void MediaFileScanned(MediaFileScannedEvent e)
    {
        SearchInfo = e.FilePath;
        this.RaisePropertyChanged(nameof(SearchInfo));
    }

    private void ArrangeByAlbum()
    {
        lock (_syncLock)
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
    }

    private void ArrangeByArtist()
    {
        lock (_syncLock)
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
    }

    private void ArrangeByNewest()
    {
    }

    private void ArrangeByYear()
    {
        lock (_syncLock)
        {
            var sortedAlbums = Albums.OrderBy(a => a.Album.Year).ToList();
            UpdateAlbumList(sortedAlbums);
        }
    }

    private void ScanForMedia()
    {
        _mediaLibrary.DirectoryPath = "/home/damien/Music";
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
        var albumToUpdate = Albums.FirstOrDefault(a => a.Album.Id == e.Album.Id);
        albumToUpdate?.ArtworkUpdated();
    }
    
    private void PerformSearch(string query)
    {
        lock (_syncLock)
        {
            Albums.Clear();
            _mediaLibrary.SearchAlbums(query);
        }
    }
}
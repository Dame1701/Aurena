// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Services;
using Audora.Views;
using Avalonia.Controls;
using DynamicData;
using ReactiveUI;

namespace Audora.ViewModels;

public class PodcastsPluginViewModel : ReactiveObject, IMediaPluginViewModel
{
    private readonly string[] _articles = ["The ", "A ", "An "];

    private string _searchText = string.Empty;
    
    private readonly IMemoryMessageBus _messageBus;
    
    private readonly IMediaLibrary _mediaLibrary;

    public string ViewName => "Podcasts";
    
    public UserControl View { get; }
    
    public MediaPlugin MediaPluginType => MediaPlugin.Podcast;

    public AlbumListSortMode SortMode { get; set; } = AlbumListSortMode.Album;
    
    public ObservableCollection<AlbumViewModel> Albums { get; } = [];

    public string SearchText
    {
        get => _searchText;
        set => this.RaiseAndSetIfChanged(ref _searchText, value);
    }

    public string? OperationInfo { get; private set; }

    public ICommand ChangeSortModeCommand { get; }

    public ICommand ScanForMediaCommand { get; }
    
    public PodcastsPluginViewModel(
        IMemoryMessageBus messageBus,
        IMediaLibrary mediaLibrary)
    {
        _mediaLibrary = mediaLibrary;

        _messageBus = messageBus;
        
        ChangeSortModeCommand = ReactiveCommand.Create<AlbumListSortMode>(ApplySortMode);
        
        View = new PodcastsPluginView();
        View.DataContext = this;
    }

    public void PerformSearch(string query)
    {
        Albums.Clear();
        _mediaLibrary.SearchAlbums(query);
    }
    
    public void GetItemsFromDb()
    {
        _mediaLibrary.GetAlbumsFromDb();
    }

    private void PodcastsAdded(AlbumsAddedEvent e)
    {
       
    }
    
    private void PodcastUpdated(AlbumUpdatedEvent e)
    {
        var existingAlbum = Albums.Single(x => x.Album.Id == e.Album.Id);
        existingAlbum.Album = e.Album;
        
        _messageBus.Publish(new MediaBrowserAlbumUpdatedEvent(e.Album));
    }
    
    private void PodcastRemoved(AlbumRemovedEvent e)
    {
        var existingAlbum = Albums.Single(x => x.Album.Id == e.AlbumId);
        Albums.Remove(existingAlbum);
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

    private void UpdateAlbumList(List<AlbumViewModel> albums)
    {
        Albums.Clear();
        Albums.AddRange(albums);
        this.RaisePropertyChanged(nameof(Albums));
    }
}
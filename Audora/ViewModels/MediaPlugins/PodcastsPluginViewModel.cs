// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Services;
using Audora.Views;
using Avalonia.Controls;
using ReactiveUI;

namespace Audora.ViewModels;

public class PodcastsPluginViewModel : ReactiveObject, IMediaPluginViewModel
{
    private string _searchText = string.Empty;
    
    private readonly IMemoryMessageBus _messageBus;
    
    private readonly IMediaLibrary _mediaLibrary;

    public string ViewName => "Podcasts";
    
    public UserControl View { get; }
    
    public MediaPlugin MediaPluginType => MediaPlugin.Podcast;

    public AlbumListSortMode SortMode { get; set; } = AlbumListSortMode.Album;
    
    public ObservableCollection<PodcastViewModel> Podcasts { get; } = [];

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
    }
    
    private void PodcastRemoved(AlbumRemovedEvent e)
    {
       
    }
    
    private void ApplySortMode(AlbumListSortMode sortMode)
    {
        SortMode = sortMode;
        this.RaisePropertyChanged(nameof(SortMode));
    }
    
    private void SortByPodcast()
    {
    }

    private void SortByArtist()
    {
        
    }

    private void SortByDateAdded()
    {
    }

    private void SortByYear()
    {
        
    }

    private void UpdateAlbumList(List<AlbumViewModel> albums)
    {
       
    }
}
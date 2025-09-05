// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Controls.MediaPlugins;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.ViewModels;
using Avalonia.Controls;
using Material.Icons;
using Podcast.Plugin.Views;
using ReactiveUI;

namespace Podcast.Plugin.ViewModels;

public class PodcastsPluginViewModel : ReactiveObject, IPodcastsPluginViewModel
{
    private string _searchText = string.Empty;
    
    private readonly IMemoryMessageBus _messageBus;

    public MaterialIconKind Icon => MaterialIconKind.Podcast;

    public string PluginName => "Podcasts";

    public string FriendlyName => "Podcasts";

    public UserControl View { get; }

    public ITrackCollection GetItem(Guid id)
    {
        throw new NotImplementedException();
    }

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
        IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;
        
        ChangeSortModeCommand = ReactiveCommand.Create<AlbumListSortMode>(ApplySortMode);
        
        View = new PodcastsPluginView();
        View.DataContext = this;
    }

    public void PerformSearch(string searchterms)
    {
        
    }
    
    public void GetPodcastsFromDb()
    {
        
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

    private void UpdatePodcastList(List<PodcastViewModel> podcasts)
    {
       
    }
}
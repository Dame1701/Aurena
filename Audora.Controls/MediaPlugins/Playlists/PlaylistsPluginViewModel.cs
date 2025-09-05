// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Avalonia.Controls;
using Avalonia.Threading;
using DynamicData;
using Material.Icons;
using ReactiveUI;

namespace Audora.Controls.MediaPlugins;

public class PlaylistsPluginViewModel : ReactiveObject, IPlaylistPluginViewModel
{
    private string _searchText = string.Empty;

    private readonly IMemoryMessageBus _messageBus;

    public MaterialIconKind Icon => MaterialIconKind.PlaylistMusic;
    
    public string PluginName => "Playlists";

    public string FriendlyName => "Playlists";
    
    public UserControl View { get; }

    public MediaPlugin MediaPluginType => MediaPlugin.Playlist;

    public AlbumListSortMode SortMode { get; set; } = AlbumListSortMode.Album;

    public ObservableCollection<PlaylistViewModel> Playlists { get; } = [];

    public string SearchText
    {
        get => _searchText;
        set => this.RaiseAndSetIfChanged(ref _searchText, value);
    }

    public string? OperationInfo { get; private set; }
    public ICommand ChangeSortModeCommand { get; }
    public ICommand ScanForMediaCommand { get; }

    public PlaylistsPluginViewModel(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;
        _messageBus.Subscribe<PlaylistsAddedEvent>(PlaylistsAdded);
        _messageBus.Subscribe<PlaylistAddedEvent>(PlaylistAdded);
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated);
        _messageBus.Subscribe<PlaylistRemovedEvent>(PlaylistRemoved);

        ChangeSortModeCommand = ReactiveCommand.Create<AlbumListSortMode>(ApplySortMode);

        ScanForMediaCommand = ReactiveCommand.Create(ScanForMedia);

        View = new PlaylistsPluginView();
        View.DataContext = this;
    }

    public void PerformSearch(string searchterms)
    {
    }

    public void GetPlaylistsFromDb()
    {
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.PlaylistMediaLibraryId));
    }

    public ITrackCollection GetItem(Guid id)
    {
        return Playlists
            .Where(x => x.Playlist.CollectionId == id)
            .Select(x => x.Playlist)
            .Single();
    }

    private void PlaylistsAdded(PlaylistsAddedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                Playlists.AddRange(e.Playlists
                    .Where(a => Playlists.All(p => p.Playlist.Id != a.Id))
                    .Select(a => new PlaylistViewModel(_messageBus, a)));
            }
            catch (Exception exception)
            {
                Debug.WriteLine(exception);
            }
        });
    }

    private void PlaylistAdded(PlaylistAddedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                Playlists.Add(new PlaylistViewModel(_messageBus, e.Playlist));
            }
            catch (Exception exception)
            {
                Debug.WriteLine(exception);
            }
        });
    }

    private void PlaylistUpdated(PlaylistUpdatedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                var existingPlaylist = Playlists.Single(x => x.Playlist.Id == e.Playlist.Id);
                existingPlaylist.Playlist = e.Playlist;
            }
            catch (Exception exception)
            {
                Debug.WriteLine(exception);
            }
        });
    }

    private void PlaylistRemoved(PlaylistRemovedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                var existingPlaylist = Playlists.Single(x => x.Playlist.Id == e.Id);
                Playlists.Remove(existingPlaylist);
            }
            catch (Exception exception)
            {
                Debug.WriteLine(exception);
            }
        });
    }

    private void ApplySortMode(AlbumListSortMode sortMode)
    {
    }

    private void ScanForMedia()
    {
    }
}
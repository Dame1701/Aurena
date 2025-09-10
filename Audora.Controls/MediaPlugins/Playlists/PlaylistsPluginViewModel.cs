// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Diagnostics;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Avalonia.Threading;
using DynamicData;
using Material.Icons;
using ReactiveUI;

namespace Audora.Controls.MediaPlugins;

public class PlaylistsPluginViewModel : MediaPluginViewModel
{
    private string _searchText = string.Empty;

    private readonly IMemoryMessageBus _messageBus;

    public override MaterialIconKind Icon => MaterialIconKind.PlaylistMusic;
    
    public override string PluginName => "Playlists";

    public override string FriendlyName => "Playlists";
    
    public override MediaPlugin MediaPluginType => MediaPlugin.Playlist;
    
    public ObservableCollection<PlaylistViewModel> Playlists { get; } = [];

    public string SearchText
    {
        get => _searchText;
        set => this.RaiseAndSetIfChanged(ref _searchText, value);
    }
    
    public PlaylistsPluginViewModel(IMemoryMessageBus messageBus) : base(new PlaylistsPluginView())
    {
        _messageBus = messageBus;
        _messageBus.Subscribe<PlaylistsAddedEvent>(PlaylistsAdded);
        _messageBus.Subscribe<PlaylistAddedEvent>(PlaylistAdded);
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated);
        _messageBus.Subscribe<PlaylistRemovedEvent>(PlaylistRemoved);
    }
    
    public void GetPlaylistsFromDb()
    {
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.PlaylistMediaLibraryId));
    }

    public override ITrackCollection GetItem(Guid id)
    {
        return Playlists
            .Where(x => x.Playlist.CollectionId == id)
            .Select(x => x.Playlist)
            .Single();
    }

    public override void PerformSearch(string searchTerms)
    {
        throw new NotImplementedException();
    }

    protected override void ScanForMedia()
    {
        throw new NotImplementedException();
    }

    protected override void SortByAlbum()
    {
        throw new NotImplementedException();
    }

    protected override void SortByArtist()
    {
        throw new NotImplementedException();
    }

    protected override void SortByYear()
    {
        throw new NotImplementedException();
    }

    protected override void SortByDateAdded()
    {
        throw new NotImplementedException();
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
}
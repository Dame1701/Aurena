// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Audora.Core.Events;
using Audora.Core.Extensions;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.UI;
using Audora.UI.Icons;
using Avalonia.Threading;
using DynamicData;
using Material.Icons;
using Microsoft.Extensions.Logging;
using Playlist.Plugin.Events;
using Playlist.Plugin.TrackList;
using ReactiveUI;

namespace Playlist.Plugin;

public class PlaylistsPluginViewModel : MediaPluginViewModel
{
    private readonly ILogger<PlaylistsPluginViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly PlaylistTrackListViewModel _trackListViewModel;

    public PlaylistsPluginViewModel(
        IMemoryMessageBus messageBus,
        PlaylistTrackListViewModel trackListViewModel,
        ILogger<PlaylistsPluginViewModel> logger)
    {
        _logger = logger;
        _messageBus = messageBus;
        _trackListViewModel = trackListViewModel;
        _messageBus.Subscribe<PlaylistsAddedEvent>(PlaylistsAdded).BindToApplicationLifetime();
        _messageBus.Subscribe<PlaylistAddedEvent>(PlaylistAdded).BindToApplicationLifetime();
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated).BindToApplicationLifetime();
        _messageBus.Subscribe<PlaylistRemovedEvent>(PlaylistRemoved).BindToApplicationLifetime();
    }

    public override IconDescriptor Icon => MaterialIconKind.PlaylistMusic;

    public override string PluginName => "Playlists";

    public override string FriendlyName => "Playlists";

    public override IPluginDetailsViewModel DetailsViewModel => _trackListViewModel;

    public ObservableCollection<PlaylistViewModel> Playlists { get; } = [];

    public string SearchText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    protected override Task InitialiseAsync()
    {
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.PlaylistMediaLibraryId));
        return Task.CompletedTask;
    }

    public override void PerformSearch(string searchTerms)
    {
    }

    protected override void ScanForMedia()
    {
    }

    protected override void SortByAlbum()
    {
    }

    protected override void SortByArtist()
    {
    }

    protected override void SortByYear()
    {
    }

    protected override void SortByDateAdded()
    {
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
                _logger.LogUiOperationFailed("add playlists batch", exception);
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
                _logger.LogUiOperationFailed("add playlist", exception);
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
                _logger.LogUiOperationFailed("update playlist", exception);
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
                _logger.LogUiOperationFailed("remove playlist", exception);
            }
        });
    }
}
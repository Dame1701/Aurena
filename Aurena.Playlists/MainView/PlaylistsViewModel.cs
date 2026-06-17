// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Playlists.Events;
using Aurena.Playlists.Services;
using Aurena.Playlists.TrackList;
using Aurena.UI;
using Aurena.UI.Extensions;
using Aurena.UI.Icons;
using Aurena.UI.Threading;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.Playlists;

public class PlaylistsViewModel : MediaPluginViewModel
{
    private readonly IDispatcher _dispatcher;
    private readonly ILogger<PlaylistsViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly ISmartPlaylistRefresher _refresher;
    private readonly PlaylistTrackListViewModel _trackListViewModel;

    public PlaylistsViewModel(
        IMemoryMessageBus messageBus,
        PlaylistTrackListViewModel trackListViewModel,
        ISmartPlaylistRefresher refresher,
        IDispatcher dispatcher,
        ILogger<PlaylistsViewModel> logger)
    {
        _logger = logger;
        _messageBus = messageBus;
        _refresher = refresher;
        _trackListViewModel = trackListViewModel;
        _dispatcher = dispatcher;
        _messageBus.Subscribe<PlaylistsAddedEvent>(PlaylistsAdded).BindToApplicationLifetime();
        _messageBus.Subscribe<PlaylistAddedEvent>(PlaylistAdded).BindToApplicationLifetime();
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated).BindToApplicationLifetime();
        _messageBus.Subscribe<PlaylistRemovedEvent>(PlaylistRemoved).BindToApplicationLifetime();
        Playlists.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(ShowPlaylistCount));
            this.RaisePropertyChanged(nameof(PlaylistCountLabel));
        };
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Playlist;

    public override string PluginName => "Playlists";

    public override string FriendlyName => "Playlists";

    public override IPluginDetailsViewModel DetailsViewModel => _trackListViewModel;

    public ObservableCollection<PlaylistViewModel> Playlists { get; } = [];

    public bool ShowPlaylistCount => Playlists.Count > 0;

    public string PlaylistCountLabel => $"{Playlists.Count} Playlist{(Playlists.Count == 1 ? string.Empty : "s")}";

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

    private void PlaylistsAdded(PlaylistsAddedEvent e) =>
        _dispatcher.PostGuarded(_logger, "add playlists batch", () =>
            Playlists.AddRange(e.Playlists
                .Where(a => Playlists.All(p => p.Playlist.Id != a.Id))
                .Select(a => new PlaylistViewModel(_messageBus, _refresher, a))));

    private void PlaylistAdded(PlaylistAddedEvent e) =>
        _dispatcher.PostGuarded(_logger, "add playlist", () =>
            Playlists.Add(new PlaylistViewModel(_messageBus, _refresher, e.Playlist)));

    private void PlaylistUpdated(PlaylistUpdatedEvent e) =>
        _dispatcher.PostGuarded(_logger, "update playlist", () =>
        {
            var existingPlaylist = Playlists.Single(x => x.Playlist.Id == e.Playlist.Id);
            existingPlaylist.Playlist = e.Playlist;
        });

    private void PlaylistRemoved(PlaylistRemovedEvent e) =>
        _dispatcher.PostGuarded(_logger, "remove playlist", () =>
        {
            var existingPlaylist = Playlists.Single(x => x.Playlist.Id == e.Id);
            Playlists.Remove(existingPlaylist);
        });
}
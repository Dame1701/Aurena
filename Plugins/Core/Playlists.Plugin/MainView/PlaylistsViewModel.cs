// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Windows.Input;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.UI;
using Aurena.UI.Extensions;
using Aurena.UI.Icons;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Logging;
using Playlists.Plugin.Events;
using Playlists.Plugin.Import;
using Playlists.Plugin.Shared;
using Playlists.Plugin.TrackList;
using ReactiveUI;

namespace Playlists.Plugin.MainView;

public class PlaylistsViewModel : MediaPluginViewModel
{
    private readonly IPlaylistImportService _importService;
    private readonly ILogger<PlaylistsViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly Func<TrackCollectionSnapshot, PlaylistViewModel> _playlistFactory;
    private readonly PlaylistTrackListViewModel _trackListViewModel;

    public PlaylistsViewModel(
        IMemoryMessageBus messageBus,
        PlaylistTrackListViewModel trackListViewModel,
        IPlaylistImportService importService,
        ILogger<PlaylistsViewModel> logger,
        Func<TrackCollectionSnapshot, PlaylistViewModel> playlistFactory,
        IDispatcher dispatcher)
        : base(dispatcher)
    {
        _messageBus = messageBus;
        _importService = importService;
        _logger = logger;
        _playlistFactory = playlistFactory;
        _trackListViewModel = trackListViewModel;
        ImportPlaylistCommand = ReactiveCommand.CreateFromTask(ImportPlaylistAsync);
        _messageBus.Subscribe<PlaylistsAddedEvent>(PlaylistsAdded);
        _messageBus.Subscribe<PlaylistAddedEvent>(PlaylistAdded);
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated);
        _messageBus.Subscribe<PlaylistRemovedEvent>(PlaylistRemoved);
        Playlists.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(ShowPlaylistCount));
            this.RaisePropertyChanged(nameof(PlaylistCountLabel));
        };
    }

    /// <summary>The Import-playlist button on the tab's footer bar. The picker is owned by the view.</summary>
    public ICommand ImportPlaylistCommand { get; }

    /// <summary>
    ///     Set by the View to open a file picker for an <c>.m3u8</c> to import, returning the chosen path or
    ///     null if cancelled. The picker needs a TopLevel, which only the view has.
    /// </summary>
    public Func<Task<string?>>? PickPlaylistFile { get; set; }

    /// <summary>
    ///     Set by the View to surface the import outcome (e.g. "3 files were missing and skipped"). Optional.
    /// </summary>
    public Func<string, Task>? ShowImportMessage { get; set; }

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

    // Requested once; the playlist add/update/remove subscriptions keep the list fresh thereafter. Re-requesting
    // on every tab switch re-streamed the whole set needlessly.
    protected override Task InitialiseOnceAsync()
    {
        _messageBus.PublishLatest(new MediaLibraryRequestItemsEvent(MediaLibraryIds.PlaylistMediaLibraryId), MediaLibraryIds.PlaylistMediaLibraryId);
        return Task.CompletedTask;
    }

    protected override void ScanForMedia()
    {
    }

    // The button path: ask the view for a file, then import it. A cancelled picker is a no-op.
    private async Task ImportPlaylistAsync()
    {
        if (PickPlaylistFile is null)
        {
            return;
        }

        var path = await PickPlaylistFile();
        if (!string.IsNullOrWhiteSpace(path))
        {
            await ImportFromFileAsync(path);
        }
    }

    /// <summary>
    ///     Imports an exported <c>.m3u8</c> as a linked playlist — shared by the footer button and a file
    ///     dropped on the tab. It references the audio files in place (no copy, no media pool); the import
    ///     service does the parse, link and publish. A shortfall (files that have since moved/gone) is
    ///     surfaced, not silently dropped.
    /// </summary>
    public async Task ImportFromFileAsync(string path)
    {
        try
        {
            var result = await _importService.ImportAsync(path);
            if (result.Skipped > 0 && ShowImportMessage is not null)
            {
                await ShowImportMessage(
                    $"Imported '{result.PlaylistName}' with {result.Imported} track(s). " +
                    $"{result.Skipped} file(s) could not be found and were skipped.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to import playlist from '{Path}'", path);
            if (ShowImportMessage is not null)
            {
                await ShowImportMessage("The playlist could not be imported — see logs for details.");
            }
        }
    }

    private void PlaylistsAdded(PlaylistsAddedEvent e) =>
        OnUi(() =>
            Playlists.AddRange(e.Playlists
                .Where(a => Playlists.All(p => p.Snapshot.Id != a.Id))
                .Select(a => _playlistFactory(a))));

    private void PlaylistAdded(PlaylistAddedEvent e) =>
        OnUi(() =>
            Playlists.Add(_playlistFactory(e.Playlist)));

    private void PlaylistUpdated(PlaylistUpdatedEvent e) =>
        OnUi(() =>
        {
            var existingPlaylist = Playlists.Single(x => x.Snapshot.Id == e.Playlist.Id);
            existingPlaylist.Snapshot = e.Playlist;
        });

    private void PlaylistRemoved(PlaylistRemovedEvent e) =>
        OnUi(() =>
        {
            var existingPlaylist = Playlists.Single(x => x.Snapshot.Id == e.Id);
            Playlists.Remove(existingPlaylist);
        });
}
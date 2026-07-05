// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Editor;
using Playlists.Plugin.Events;
using Playlists.Plugin.Services;
using ReactiveUI;

namespace Playlists.Plugin.Shared;

public class PlaylistViewModel : ViewModelBase
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly ISmartPlaylistRefresher _refresher;

    private Playlist _playlist;

    public PlaylistViewModel(IMemoryMessageBus messageBus, ISmartPlaylistRefresher refresher, Playlist playlist)
    {
        _messageBus = messageBus;
        _refresher = refresher;

        _playlist = playlist;
        PlaylistSelectedCommand = ReactiveCommand.CreateFromTask(PlaylistSelectedAsync);

        // Built-in (system-generated) playlists are re-seeded on every launch, so renaming one doesn't
        // stick — block the double-click rename for them. Delete is gated the same way in the editor.
        var canRename = this.WhenAnyValue(x => x.IsBuiltIn).Select(b => !b);
        BeginRenameCommand = ReactiveCommand.Create(BeginRename, canRename);
        CommitRenameCommand = ReactiveCommand.Create(CommitRename);
        CancelRenameCommand = ReactiveCommand.Create(CancelRename);
    }

    public Playlist Playlist
    {
        get => _playlist;
        set
        {
            _playlist = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(Name));
            this.RaisePropertyChanged(nameof(IsSmart));
            this.RaisePropertyChanged(nameof(IsBuiltIn));
            this.RaisePropertyChanged(nameof(CanEditDefinition));
            this.RaisePropertyChanged(nameof(TypeIcon));
        }
    }

    public ICommand PlaylistSelectedCommand { get; }

    public ICommand BeginRenameCommand { get; }

    public ICommand CommitRenameCommand { get; }

    public ICommand CancelRenameCommand { get; }

    public bool IsRenaming
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string EditingName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string Name => Playlist.Name;

    public bool IsSmart => Playlist.IsSmart;

    public bool IsBuiltIn => Playlist.IsBuiltIn;

    // Only user-defined smart playlists can have their query edited; built-ins are read-only.
    public bool CanEditDefinition => Playlist.IsSmart && !Playlist.IsBuiltIn;

    // The list glyph that distinguishes manual / user-smart / built-in playlists at a glance.
    public IconDescriptor TypeIcon => Playlist switch
    {
        { IsBuiltIn: true } => PackIconPhosphorIconsKind.Star,
        { IsSmart: true } => PackIconPhosphorIconsKind.GearSix,
        _ => PackIconPhosphorIconsKind.Playlist
    };

    public void SyncTracks(ObservableCollection<TrackItemViewModel> tracks)
    {
        _playlist.SyncTracks(tracks.Select(x => x.PlaylistTrack).ToList());
    }

    private async Task PlaylistSelectedAsync()
    {
        // Re-run a smart playlist's query before opening so it reflects the current library (new tracks,
        // changed play counts, rolled-forward relative dates). Awaited so the open lands on the fresh set;
        // a no-op for manual playlists.
        await _refresher.RefreshAsync(Playlist);

        // One orchestrated navigation: the host loads the playlist into the detail view and switches
        // the view in sequence, so the tracks view never briefly shows the previously-opened playlist.
        _messageBus.Publish(new OpenCollectionEvent(Playlist));
    }

    private void BeginRename()
    {
        EditingName = Playlist.Name;
        IsRenaming = true;
    }

    private void CommitRename()
    {
        if (IsRenaming && !string.IsNullOrWhiteSpace(EditingName))
        {
            Playlist.Name = EditingName;
            this.RaisePropertyChanged(nameof(Name));
            _messageBus.Publish(new SavePlaylistEvent(Playlist));
        }

        IsRenaming = false;
    }

    private void CancelRename()
    {
        IsRenaming = false;
    }
}
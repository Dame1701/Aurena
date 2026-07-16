// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Events;
using Playlists.Plugin.Services;
using ReactiveUI;

namespace Playlists.Plugin.Shared;

public class PlaylistViewModel : ViewModelBase
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly ISmartPlaylistRefresher _refresher;

    private PlaylistSnapshot _snapshot;

    // The ctor takes the public TrackCollectionSnapshot base so the public factory signature never mentions
    // the internal PlaylistSnapshot; a playlist grid/editor item is always a PlaylistSnapshot, so downcast.
    public PlaylistViewModel(IMemoryMessageBus messageBus, ISmartPlaylistRefresher refresher, TrackCollectionSnapshot playlist)
    {
        _messageBus = messageBus;
        _refresher = refresher;

        _snapshot = (PlaylistSnapshot)playlist;
        PlaylistSelectedCommand = ReactiveCommand.CreateFromTask(PlaylistSelectedAsync);

        // Built-in (system-generated) playlists are re-seeded on every launch, so renaming one doesn't
        // stick — block the double-click rename for them. Delete is gated the same way in the editor.
        var canRename = this.WhenAnyValue(x => x.IsBuiltIn).Select(b => !b);
        BeginRenameCommand = ReactiveCommand.Create(BeginRename, canRename);
        CommitRenameCommand = ReactiveCommand.Create(CommitRename);
        CancelRenameCommand = ReactiveCommand.Create(CancelRename);
    }

    // The immutable snapshot this item renders. Replaced wholesale (never mutated) when a refresh or an
    // update event delivers a new one. Internal: the mutable entity never reaches a view, and XAML binds
    // the derived display properties below, not this.
    internal PlaylistSnapshot Snapshot
    {
        get => _snapshot;
        set
        {
            _snapshot = value;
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

    public string Name => Snapshot.Name;

    public bool IsSmart => Snapshot.IsSmart;

    public bool IsBuiltIn => Snapshot.IsBuiltIn;

    // Only user-defined smart playlists can have their query edited; built-ins are read-only.
    public bool CanEditDefinition => Snapshot.IsSmart && !Snapshot.IsBuiltIn;

    // The list glyph that distinguishes manual / user-smart / built-in playlists at a glance.
    public IconDescriptor TypeIcon => Snapshot switch
    {
        { IsBuiltIn: true } => PackIconPhosphorIconsKind.Star,
        { IsSmart: true } => PackIconPhosphorIconsKind.GearSix,
        _ => PackIconPhosphorIconsKind.Playlist
    };

    private async Task PlaylistSelectedAsync()
    {
        // Re-run a smart playlist's query before opening so it reflects the current library (new tracks,
        // changed play counts, rolled-forward relative dates), adopting the fresh snapshot; a no-op for
        // manual playlists. Awaited so the open lands on the fresh set.
        Snapshot = (PlaylistSnapshot)await _refresher.RefreshAsync(Snapshot);

        // One orchestrated navigation: the host loads the playlist into the detail view and switches
        // the view in sequence, so the tracks view never briefly shows the previously-opened playlist.
        _messageBus.Publish(new OpenCollectionEvent(Snapshot));
    }

    private void BeginRename()
    {
        EditingName = Snapshot.Name;
        IsRenaming = true;
    }

    private void CommitRename()
    {
        if (IsRenaming && !string.IsNullOrWhiteSpace(EditingName))
        {
            _messageBus.Publish(new SavePlaylistEvent(Snapshot.ToWrite(EditingName)));
        }

        IsRenaming = false;
    }

    private void CancelRename()
    {
        IsRenaming = false;
    }
}

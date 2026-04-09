// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Serializers;
using Audora.UI.Editors;
using Avalonia.Threading;
using DynamicData;
using Material.Icons;
using Microsoft.Extensions.Logging;
using Playlist.Plugin.Events;
using Playlist.Plugin.Models;
using ReactiveUI;

namespace Playlist.Plugin.Editor;

public class PlaylistsEditorViewModel : EditorViewModel
{
    private readonly ILogger<PlaylistsEditorViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IMessageSerializer<byte[]> _serializer;
    private PlaylistViewModel? _selectedPlaylist;

    public PlaylistsEditorViewModel(
        IMemoryMessageBus messageBus,
        IMessageSerializer<byte[]> serializer,
        ILogger<PlaylistsEditorViewModel> logger)
    {
        PlaylistTracks = new ReadOnlyObservableCollection<TrackItemViewModel>(_playlistTracks);

        _logger = logger;
        _messageBus = messageBus;
        _serializer = serializer;

        NewPlaylistCommand = ReactiveCommand.Create(NewPlaylist);
        CopyPlaylistCommand = ReactiveCommand.Create(CopyPlaylist);
        RemovePlaylistCommand = ReactiveCommand.CreateFromTask(RemovePlaylistAsync);

        _messageBus.Subscribe<PlaylistsAddedEvent>(PlaylistsAdded);
        _messageBus.Subscribe<PlaylistAddedEvent>(PlaylistAdded);
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated);
        _messageBus.Subscribe<PlaylistRemovedEvent>(PlaylistRemoved);
    }

    private ObservableCollection<TrackItemViewModel> _playlistTracks { get; } = [];

    public override MaterialIconKind Icon => MaterialIconKind.PlaylistEdit;

    public override string FriendlyName => "Playlists";

    public override string EditorName => "Playlists";

    public override bool Resizable => true;
    
    public override double MinWidth => 610;

    public ObservableCollection<PlaylistViewModel> Playlists { get; } = [];

    public PlaylistViewModel? SelectedPlaylist
    {
        get => _selectedPlaylist;
        set
        {
            _selectedPlaylist = value;

            _playlistTracks.Clear();

            if (_selectedPlaylist is not null)
            {
                _playlistTracks.AddRange(
                    _selectedPlaylist.Playlist.PlaylistTracks
                        .OrderBy(x => x.Index)
                        .Select(x => new TrackItemViewModel(x, DeleteTrack)));
            }

            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(PlaylistTracks));
        }
    }

    public ReadOnlyObservableCollection<TrackItemViewModel> PlaylistTracks { get; }

    /// <summary>
    ///     Set by the View so the ViewModel can request confirmation without taking a UI dependency.
    ///     Returns true if the user confirmed, false otherwise.
    /// </summary>
    public Func<Task<bool>>? ConfirmDeletePlaylist { get; set; }

    public ICommand NewPlaylistCommand { get; }

    public ICommand CopyPlaylistCommand { get; }

    public ICommand RemovePlaylistCommand { get; }

    public override Task InitialiseAsync()
    {
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.PlaylistMediaLibraryId));
        return Task.CompletedTask;
    }

    public void AddTrack(PlaylistTrack track, int? position = null)
    {
        if (_selectedPlaylist is null)
        {
            return;
        }

        if (position.HasValue)
        {
            _playlistTracks.Insert(position.Value, new TrackItemViewModel(track, DeleteTrack));
        }
        else
        {
            _playlistTracks.Add(new TrackItemViewModel(track, DeleteTrack));
        }

        _selectedPlaylist.SyncTracks(_playlistTracks);

        _messageBus.Publish(new PlaylistUpdatedEvent(_selectedPlaylist.Playlist));
    }

    public void MoveTrack(TrackItemViewModel oldTrackPosition, TrackItemViewModel? newTrackPosition, bool insertBefore)
    {
        var oldIndex = PlaylistTracks.IndexOf(oldTrackPosition);
        if (oldIndex < 0)
        {
            return;
        }

        if (newTrackPosition is null || newTrackPosition == oldTrackPosition)
        {
            if (newTrackPosition is null)
            {
                // Dropped in empty space → move to end
                if (oldIndex == PlaylistTracks.Count - 1)
                {
                    return;
                }

                _playlistTracks.RemoveAt(oldIndex);
                _playlistTracks.Add(oldTrackPosition);
            }
            else
            {
                return;
            }
        }
        else
        {
            var targetIndex = PlaylistTracks.IndexOf(newTrackPosition);
            if (targetIndex < 0)
            {
                return;
            }

            var insertIndex = insertBefore ? targetIndex : targetIndex + 1;
            _playlistTracks.RemoveAt(oldIndex);
            if (oldIndex < insertIndex)
            {
                insertIndex--;
            }

            _playlistTracks.Insert(Math.Clamp(insertIndex, 0, _playlistTracks.Count), oldTrackPosition);
        }

        if (_selectedPlaylist is not null)
        {
            _selectedPlaylist.SyncTracks(_playlistTracks);
            _messageBus.Publish(new PlaylistUpdatedEvent(_selectedPlaylist.Playlist));
        }
    }

    private void NewPlaylist()
    {
        var playlist = new Models.Playlist("New Playlist");
        _messageBus.Publish(new AddPlaylistEvent(playlist));
    }

    private void CopyPlaylist()
    {
        if (SelectedPlaylist == null)
        {
        }
    }

    private async Task RemovePlaylistAsync()
    {
        if (SelectedPlaylist is null)
        {
            return;
        }

        if (ConfirmDeletePlaylist is not null)
        {
            var confirmed = await ConfirmDeletePlaylist();
            if (!confirmed)
            {
                return;
            }
        }

        _messageBus.Publish(new RemovePlaylistEvent(SelectedPlaylist.Playlist.Id));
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

                if (SelectedPlaylist is null)
                {
                    SelectedPlaylist = Playlists.FirstOrDefault();
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to load playlists into editor");
            }
        });
    }

    private void PlaylistAdded(PlaylistAddedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            var playlistVm = new PlaylistViewModel(_messageBus, e.Playlist);
            Playlists.Add(playlistVm);

            SelectedPlaylist = playlistVm;
            this.RaisePropertyChanged(nameof(SelectedPlaylist));
        });
    }

    private void PlaylistUpdated(PlaylistUpdatedEvent e)
    {
        if (_selectedPlaylist is null || e.Playlist.Id != _selectedPlaylist.Playlist.Id)
        {
            return;
        }

        Dispatcher.UIThread.InvokeAsync(() =>
        {
            _playlistTracks.Clear();
            _playlistTracks.AddRange(
                e.Playlist.PlaylistTracks
                    .OrderBy(x => x.Index)
                    .Select(x => new TrackItemViewModel(x, DeleteTrack)));
            this.RaisePropertyChanged(nameof(PlaylistTracks));
        });
    }

    private void PlaylistRemoved(PlaylistRemovedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            var playlist = Playlists.FirstOrDefault(p => p.Playlist.Id == e.Id);
            if (playlist is null)
            {
                return;
            }

            Playlists.Remove(playlist);

            if (SelectedPlaylist == playlist)
            {
                SelectedPlaylist = Playlists.FirstOrDefault();
            }
        });
    }

    private void DeleteTrack(TrackItemViewModel track)
    {
        if (SelectedPlaylist is null)
        {
            return;
        }

        _playlistTracks.Remove(track);
        SelectedPlaylist.SyncTracks(_playlistTracks);
        _messageBus.Publish(new PlaylistUpdatedEvent(SelectedPlaylist.Playlist));
    }
}
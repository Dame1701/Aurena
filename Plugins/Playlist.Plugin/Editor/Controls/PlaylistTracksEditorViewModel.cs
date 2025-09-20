// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Audora.Core.Serializers;
using Audora.Core.TypedIds;
using ReactiveUI;

namespace Playlist.Plugin.Editor;

public class PlaylistTracksEditorViewModel : ReactiveObject
{
    public PlaylistId Id => _playlist.Id;
    
    public string Name => _playlist.Name;
    
    public ObservableCollection<PlaylistTrackViewModel> PlaylistTracks { get; } = [];

    private Audora.Core.Models.Playlist _playlist;

    public PlaylistTracksEditorViewModel(Audora.Core.Models.Playlist playlist)
    {
        _playlist = playlist;

        foreach (var playlistTrack in playlist.PlaylistTracks)
        {
            PlaylistTracks.Add(new PlaylistTrackViewModel(playlistTrack, null!));
        }
    }

    public void Update(Audora.Core.Models.Playlist playlist)
    {
        _playlist = playlist;
    }

    public Audora.Core.Models.Playlist Clone(IMessageSerializer<byte[]> serializer)
    {
        return serializer.Clone(_playlist);
    }
}
// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Audora.Core.Models;
using Audora.Core.Serializers;
using Audora.UI.Common;
using ReactiveUI;

namespace Playlist.Plugin.Editor;

public class PlaylistTracksViewModel : ReactiveObject
{
    public string Name { get; }
    
    public ObservableCollection<TrackItemViewModel> PlaylistTracks { get; } = [];
    
    public PlaylistTracksViewModel(Audora.Core.Models.Playlist playlist)
    {
        Name = playlist.Name;
        
        foreach (var playlistTrack in playlist.PlaylistTracks)
        {
            PlaylistTracks.Add(new TrackItemViewModel(playlistTrack, null!));
        }
    }

    public void AddTrack(Track track, TrackViewModel? targetTrackVm = null)
    {
    }
    
    public void Update(Audora.Core.Models.Playlist playlist)
    {
    }

    public Audora.Core.Models.Playlist Clone(IMessageSerializer<byte[]> serializer)
    {
        return null;
    }
}
using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.ViewModels;

namespace MusicPlayer.Services;

public interface IAlbumService
{
    public AlbumViewModel? SelectedAlbum { get; }
    
    public void ChangeSelectedAlbum(AlbumViewModel? newAlbum);
    
    public TrackViewModel? SelectedTrack { get; set; }

    public TrackViewModel? GetPreviousTrack();

    public TrackViewModel? GetNextTrack();
}

internal class AlbumService(
    IMemoryMessageBus messageBus) : IAlbumService
{
    public AlbumViewModel? SelectedAlbum { get; private set; }

    public TrackViewModel? SelectedTrack { get; set; }
    
    public void ChangeSelectedAlbum(AlbumViewModel? newAlbum)
    {
        SelectedAlbum = newAlbum;
        
        messageBus.Publish(new AlbumChangedEvent(newAlbum?.Album));
    }
    
    public TrackViewModel? GetPreviousTrack()
    {
        if (SelectedAlbum is null)
        {
            return null;
        }
        
        if (SelectedTrack is null)
        {
            return null;
        }
        
        var currentIndex = SelectedAlbum.Album.Tracks.IndexOf(SelectedTrack.Track);
        if (currentIndex == 0)
        {
            currentIndex = SelectedAlbum.Album.Tracks.Count - 1;
        }
        else
        {
            currentIndex--;
        }
        
        return new TrackViewModel(SelectedAlbum.Album.Tracks[currentIndex]);
    }

    public TrackViewModel? GetNextTrack()
    {
        if (SelectedAlbum is null)
        {
            return null;
        }
        
        if (SelectedTrack is null)
        {
            return null;
        }
        
        var currentIndex = SelectedAlbum.Album.Tracks.IndexOf(SelectedTrack.Track);
        if (currentIndex == SelectedAlbum.Album.Tracks.Count)
        {
            currentIndex = 0;
        }
        else
        {
            currentIndex++;
        }
        
        return new TrackViewModel(SelectedAlbum.Album.Tracks[currentIndex]);
    }
}
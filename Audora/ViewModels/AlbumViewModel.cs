// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Cache;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using ReactiveUI;

namespace Audora.ViewModels;

public class AlbumViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;

    public IAlbumArtworkCacheService AlbumArtworkCache { get; }

    public required Album Album { get; set; }

    public string? ArtworkPath => Album.ArtworkPath;

    public string Name => Album.Name;
    
    public string Artist => Album.Artist;
    
    public ICommand AlbumSelectedCommand { get; }
    
    public ICommand GetArtworkCommand { get; }
    
    public AlbumViewModel(IAlbumArtworkCacheService albumArtworkCache, IMemoryMessageBus messageBus)
    {
        AlbumArtworkCache = albumArtworkCache;
        _messageBus = messageBus;

        AlbumSelectedCommand = ReactiveCommand.Create(AlbumSelected);
        GetArtworkCommand = ReactiveCommand.Create(GetArtwork);
    }

    public void ArtworkUpdated()
    {
        this.RaisePropertyChanged(nameof(ArtworkPath));
    }
    
    private void AlbumSelected()
    {
        _messageBus.Publish(new MediaBrowserAlbumChangedEvent(Album));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Track));
    }

    private void GetArtwork()
    {
        _messageBus.Publish(new AlbumArtworkRequestEvent(Album));
    }
}
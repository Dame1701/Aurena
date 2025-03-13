// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Cache;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using ReactiveUI;

namespace Audora.ViewModels;

public class AlbumViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;

    public IAlbumArtworkCacheService AlbumArtworkCache { get; }

    private Album _album;
    public required Album Album
    {
        get => _album;
        set
        {
            _album = value;
            AlbumIdAndService.AlbumId = _album.Id;
            this.RaisePropertyChanged();
        }
    }

    public string? ArtworkPath => Album.ArtworkPath;

    public string Name => Album.Name;
    
    public string Artist => Album.Artist;
    
    public AlbumIdAndService AlbumIdAndService { get; private set; }
    
    public ICommand AlbumSelectedCommand { get; }
    
    public ICommand GetArtworkCommand { get; }
    
    public ICommand RescanAlbumCommand { get; }
    
    public AlbumViewModel(IAlbumArtworkCacheService albumArtworkCache, IMemoryMessageBus messageBus)
    {
        AlbumIdAndService = new AlbumIdAndService(albumArtworkCache);
        
        AlbumArtworkCache = albumArtworkCache;
        _messageBus = messageBus;
        
        AlbumSelectedCommand = ReactiveCommand.Create(AlbumSelected);
        GetArtworkCommand = ReactiveCommand.Create(GetArtwork);
        RescanAlbumCommand = ReactiveCommand.Create(RescanAlbum);
    }

    public void ArtworkUpdated()
    {
        AlbumIdAndService = new AlbumIdAndService(AlbumArtworkCache) { AlbumId = Album.Id };
        this.RaisePropertyChanged(nameof(AlbumIdAndService));
    }
    
    private void AlbumSelected()
    {
        _messageBus.Publish(new MediaBrowserAlbumChangedEvent(Album));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }

    private void GetArtwork()
    {
        _messageBus.Publish(new AlbumArtworkRequestEvent(Album.Id));
    }
    
    private void RescanAlbum()
    {
        _messageBus.Publish(new RescanAlbumRequestEvent(Album.Id));
    }
}

public class AlbumIdAndService(IAlbumArtworkCacheService albumArtworkCache)
{
    public IAlbumArtworkCacheService AlbumArtworkCacheService { get; } = albumArtworkCache;

    public AlbumId AlbumId { get; set; } = AlbumId.Empty;
}
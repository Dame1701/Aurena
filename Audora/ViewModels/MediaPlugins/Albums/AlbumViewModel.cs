// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Windows.Input;
using Audora.Cache;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Audora.Utilities;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;

namespace Audora.ViewModels;

public class AlbumViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;

    private readonly IAlbumArtworkCacheService _albumArtworkCache;

    private Album _album;
    public Album Album
    {
        get => _album;
        set
        {
            _album = value;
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
    
    public ICommand RevealLocationCommand { get; }
    
    public AlbumViewModel(
        IServiceProvider serviceProvider, 
        IMemoryMessageBus messageBus,
        Album album)
    {
        _albumArtworkCache = serviceProvider.GetRequiredService<IAlbumArtworkCacheService>();
        AlbumIdAndService = new AlbumIdAndService(_albumArtworkCache, album.Id);
        
        _messageBus = messageBus;
        
        AlbumSelectedCommand = ReactiveCommand.Create(AlbumSelected);
        GetArtworkCommand = ReactiveCommand.Create(GetArtwork);
        RescanAlbumCommand = ReactiveCommand.Create(RescanAlbum);
        RevealLocationCommand = ReactiveCommand.Create(RevealLocation);
        
        _album = album;
    }

    public void ArtworkUpdated()
    {
        AlbumIdAndService = new AlbumIdAndService(_albumArtworkCache, Album.Id);
        this.RaisePropertyChanged(nameof(AlbumIdAndService));
    }
    
    private void AlbumSelected()
    {
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(Album));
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

    private void RevealLocation()
    {
        FileUtilities.OpenFolder(Album.DirectoryPath);
    }
}

public class AlbumIdAndService(IAlbumArtworkCacheService albumArtworkCache, AlbumId albumId)
{
    public IAlbumArtworkCacheService AlbumArtworkCacheService { get; } = albumArtworkCache;

    public AlbumId AlbumId { get; } = albumId;
}
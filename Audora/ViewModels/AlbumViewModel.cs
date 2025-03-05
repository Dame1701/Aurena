// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Services;
using ReactiveUI;
using Album = Audora.Core.Models.Album;
using Models_Album = Audora.Core.Models.Album;

namespace Audora.ViewModels;

public class AlbumViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IAlbumPlayService _albumPlayService;
    
    public required Models_Album Album { get; set; }

    public string? ArtworkPath => Album.ArtworkPath;
    
    public ICommand AlbumSelectedCommand { get; }
    
    public ICommand GetArtworkCommand { get; }
    
    public AlbumViewModel(
        IMemoryMessageBus messageBus,
        IAlbumPlayService albumPlayService)
    {
        _messageBus = messageBus;
        _albumPlayService = albumPlayService;
        
        AlbumSelectedCommand = ReactiveCommand.Create(AlbumSelected);
        GetArtworkCommand = ReactiveCommand.Create(GetArtwork);
    }

    public void ArtworkUpdated()
    {
        this.RaisePropertyChanged(nameof(ArtworkPath));
    }
    
    private void AlbumSelected()
    {
        _messageBus.Publish(new ViewAlbumChangedEvent(Album));
        _messageBus.Publish(new AlbumViewChangedEvent(AlbumTrackListView.Track));
    }

    private void GetArtwork()
    {
        _messageBus.Publish(new AlbumArtworkRequestEvent(Album));
    }
}
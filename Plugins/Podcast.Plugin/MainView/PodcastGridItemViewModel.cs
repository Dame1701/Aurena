// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.UI;
using Audora.UI.Utilities;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;

namespace Podcast.Plugin;

public class PodcastGridItemViewModel : ReactiveObject
{
    private readonly IAlbumArtworkCacheService _albumArtworkCache;
    private readonly IMemoryMessageBus _messageBus;

    private Models.Podcast _podcast;

    public PodcastGridItemViewModel(
        IServiceProvider serviceProvider,
        IMemoryMessageBus messageBus,
        Models.Podcast podcast)
    {
        _albumArtworkCache = serviceProvider.GetRequiredService<IAlbumArtworkCacheService>();
        AlbumIdAndService = new AlbumIdAndService(_albumArtworkCache, podcast.Id);

        _messageBus = messageBus;

        AlbumSelectedCommand = ReactiveCommand.Create(AlbumSelected);
        GetArtworkCommand = ReactiveCommand.Create(GetArtwork);
        RescanAlbumCommand = ReactiveCommand.Create(RescanAlbum);
        RevealLocationCommand = ReactiveCommand.Create(RevealLocation);

        _podcast = podcast;
    }

    public Models.Podcast Podcast
    {
        get => _podcast;
        set
        {
            _podcast = value;
            this.RaisePropertyChanged();
        }
    }

    public string? ArtworkPath => Podcast.ArtworkPath;

    public string Name => Podcast.Name;

    public string Artist => Podcast.Artist;

    public AlbumIdAndService AlbumIdAndService { get; private set; }

    public ICommand AlbumSelectedCommand { get; }

    public ICommand GetArtworkCommand { get; }

    public ICommand RescanAlbumCommand { get; }

    public ICommand RevealLocationCommand { get; }

    public void ArtworkUpdated()
    {
        AlbumIdAndService = new AlbumIdAndService(_albumArtworkCache, Podcast.Id);
        this.RaisePropertyChanged(nameof(AlbumIdAndService));
    }

    private void AlbumSelected()
    {
        // These two publishes are safe as sequential fire-and-forget because their handlers
        // touch independent state (track data vs. view type). If a future subscriber to
        // MediaBrowserTrackCollectionChangedEvent also mutates _selectedMediaBrowserView,
        // consolidate both into a single event (see NavigateToPlayingCollectionEvent pattern).
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(Podcast));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }

    private void GetArtwork()
    {
        _messageBus.Publish(new AlbumArtworkRequestEvent(Podcast.Id));
    }

    private void RescanAlbum()
    {
        _messageBus.Publish(new RescanAlbumRequestEvent(Podcast.Id));
    }

    private void RevealLocation()
    {
        FileUtilities.OpenFolder(Podcast.DirectoryPath);
    }
}
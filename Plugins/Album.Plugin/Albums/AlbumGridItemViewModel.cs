// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using System.Reactive.Linq;
using System.Windows.Input;
using Album.Plugin.Tracks;
using Album.Plugin.Events;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.UI;
using Audora.UI.Utilities;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

public class AlbumGridItemViewModel : ReactiveObject
{
    private readonly IAlbumArtworkCacheService _albumArtworkCache;
    private readonly IReadOnlyList<IAlbumContextAction> _contextActions;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _scopeFactory;

    private Models.Album _album;

    public AlbumGridItemViewModel(
        IAlbumArtworkCacheService albumArtworkCache,
        IServiceScopeFactory scopeFactory,
        IMemoryMessageBus messageBus,
        IEnumerable<IAlbumContextAction> contextActions,
        Models.Album album)
    {
        _scopeFactory = scopeFactory;
        _albumArtworkCache = albumArtworkCache;
        _contextActions = contextActions.ToList();
        AlbumIdAndService = new AlbumIdAndService(_albumArtworkCache, album.Id);

        _messageBus = messageBus;
        AlbumSelectedCommand = ReactiveCommand.Create(AlbumSelected);
        GetArtworkCommand = ReactiveCommand.CreateFromTask(GetArtwork);
        RescanAlbumCommand = ReactiveCommand.Create(RescanAlbum);
        RevealLocationCommand = ReactiveCommand.CreateFromTask(RevealLocation);
        DeleteAlbumCommand = ReactiveCommand.CreateFromTask(DeleteAlbum);
        ImportArtworkCommand = ReactiveCommand.CreateFromTask(ImportArtworkAsync);

        _album = album;
    }

    public Models.Album Album
    {
        get => _album;
        set
        {
            _album = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(Name));
            this.RaisePropertyChanged(nameof(Artist));
        }
    }

    public IReadOnlyList<AlbumContextActionViewModel> ContextActions =>
        _contextActions
            .Where(a => a.CanExecute(ToContextInfo()))
            .Select(a => new AlbumContextActionViewModel(a, ToContextInfo()))
            .ToList();

    public string? ArtworkPath => Album.ArtworkPath;

    public string Name => Album.Name;

    public string Artist => Album.Artist;

    public AlbumIdAndService AlbumIdAndService { get; private set; }

    public ICommand AlbumSelectedCommand { get; }

    public ICommand GetArtworkCommand { get; }

    public ICommand RescanAlbumCommand { get; }

    public ICommand RevealLocationCommand { get; }

    public ICommand DeleteAlbumCommand { get; }

    public ICommand ImportArtworkCommand { get; }

    public Interaction<Unit, string?> ImportArtworkInteraction { get; } = new();

    public Func<Task<bool>>? ConfirmReplaceArtwork { get; set; }

    public Func<Task<DeleteAlbumOptions?>>? ConfirmDeleteAlbum { get; set; }

    public void ArtworkUpdated()
    {
        if (Album.ArtworkPath is not null)
        {
            _albumArtworkCache.PreloadArtwork(Album.Id, Album.ArtworkPath);
        }

        AlbumIdAndService = new AlbumIdAndService(_albumArtworkCache, Album.Id);
        this.RaisePropertyChanged(nameof(AlbumIdAndService));
    }

    private void AlbumSelected()
    {
        // These two publishes are safe as sequential fire-and-forget because their handlers
        // touch independent state (track data vs. view type). If a future subscriber to
        // MediaBrowserTrackCollectionChangedEvent also mutates _selectedMediaBrowserView,
        // consolidate both into a single event (see NavigateToPlayingCollectionEvent pattern).
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(Album));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }

    private async Task GetArtwork()
    {
        var forceReplace = false;
        if (File.Exists(Album.ArtworkPath) && ConfirmReplaceArtwork is not null)
        {
            forceReplace = await ConfirmReplaceArtwork();
            if (!forceReplace)
            {
                return;
            }
        }

        _messageBus.Publish(new AlbumArtworkRequestEvent(Album.Id, forceReplace));
    }

    public async Task<string?> GetMediaPoolRootAsync()
    {
        if (Album.MediaPoolId is null)
        {
            return null;
        }

        using var scope = _scopeFactory.CreateScope();
        var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();
        var pool = await mediaPoolRepository.GetByIdAsync(Album.MediaPoolId.Value);
        return pool?.RootPath;
    }

    public async Task ApplyImportedArtworkAsync(string sourcePath)
    {
        if (Album.MediaPoolId is null)
        {
            return;
        }

        using var scope = _scopeFactory.CreateScope();
        var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();
        var pool = await mediaPoolRepository.GetByIdAsync(Album.MediaPoolId.Value);
        if (pool is null)
        {
            return;
        }

        Directory.CreateDirectory(Path.Combine(pool.RootPath, FileTypes.ArtworkStoreName));
        var destPath = FileTypes.GetArtworkStorePath(pool.RootPath, Album.Id);

        await Task.Run(() => File.Copy(sourcePath, destPath, true));

        Album.MediaPool = pool;
        ArtworkUpdated();
    }

    private void RescanAlbum()
    {
        _messageBus.Publish(new RescanAlbumRequestEvent(Album.Id));
    }

    private async Task RevealLocation()
    {
        using var scope = _scopeFactory.CreateScope();
        var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();
        var path = Album.MediaPoolId.HasValue
            ? await mediaPoolRepository.ResolvePathAsync(Album.MediaPoolId.Value, Album.DirectoryPath)
            : Album.DirectoryPath;
        FileUtilities.OpenFolder(path);
    }

    private async Task ImportArtworkAsync()
    {
        var path = await ImportArtworkInteraction.Handle(Unit.Default);
        if (path is null)
        {
            return;
        }

        await ApplyImportedArtworkAsync(path);
    }

    private async Task DeleteAlbum()
    {
        DeleteAlbumOptions options;
        if (ConfirmDeleteAlbum is not null)
        {
            var result = await ConfirmDeleteAlbum();
            if (result is null)
            {
                return;
            }

            options = result;
        }
        else
        {
            options = new DeleteAlbumOptions(DeleteFiles: true);
        }

        _messageBus.Publish(new DeleteAlbumRequestEvent(Album.Id, options.DeleteFiles));
    }

    private Models.AlbumContextInfo ToContextInfo()
    {
        return new Models.AlbumContextInfo(Album.Id, Album.Name, Album.Artist, Album.DirectoryPath, Album.MediaPoolId);
    }
}
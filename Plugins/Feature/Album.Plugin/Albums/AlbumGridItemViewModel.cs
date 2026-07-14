// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using System.Reactive.Linq;
using System.Windows.Input;
using Album.Plugin.Events;
using Album.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI;
using ReactiveUI;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

internal class AlbumGridItemViewModel : ViewModelBase
{
    private readonly IAlbumArtworkCacheService _albumArtworkCache;
    private readonly IReadOnlyList<IAlbumContextAction> _contextActions;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;

    private Models.Album _album;

    public AlbumGridItemViewModel(
        IAlbumArtworkCacheService albumArtworkCache,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        IEnumerable<IAlbumContextAction> contextActions,
        Models.Album album)
    {
        _mediaPoolService = mediaPoolService;
        _albumArtworkCache = albumArtworkCache;
        _contextActions = contextActions.ToList();
        AlbumIdAndService = new AlbumIdAndService(_albumArtworkCache, album.Id);

        _messageBus = messageBus;
        AlbumSelectedCommand = ReactiveCommand.Create(AlbumSelected);
        GetArtworkCommand = ReactiveCommand.CreateFromTask(GetArtwork);
        RescanAlbumCommand = ReactiveCommand.Create(RescanAlbum);
        RevealLocationCommand = ReactiveCommand.Create(RevealLocation);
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
            this.RaisePropertyChanged(nameof(ArtworkPath));
            this.RaisePropertyChanged(nameof(HasArtwork));
        }
    }

    public IReadOnlyList<AlbumContextActionViewModel> ContextActions =>
        _contextActions
            .Where(a => a.CanExecute(ToContextInfo()))
            .Select(a => new AlbumContextActionViewModel(a, ToContextInfo()))
            .ToList();

    public string? ArtworkPath => Album.ArtworkPath;

    public bool HasArtwork => ArtworkPath is not null;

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
        this.RaisePropertyChanged(nameof(ArtworkPath));
        this.RaisePropertyChanged(nameof(HasArtwork));
    }

    private void AlbumSelected()
    {
        // Publish the (track-less) summary; the host opens it instantly and the detail hydrates the
        // tracks on demand. One orchestrated navigation — no separate hydrate round-trip.
        _messageBus.Publish(new OpenCollectionEvent(Album));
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

    public string? GetMediaPoolRoot()
        => _mediaPoolService.GetById(Album.MediaPoolId)?.RootPath;

    public async Task ApplyImportedArtworkAsync(string sourcePath)
    {
        var pool = _mediaPoolService.GetById(Album.MediaPoolId);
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

    private void RevealLocation()
    {
        var path = _mediaPoolService.Resolve(Album.MediaPoolId, Album.DirectoryPath);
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
            options = new DeleteAlbumOptions(true);
        }

        _messageBus.Publish(new DeleteAlbumRequestEvent(Album.Id, options.DeleteFiles));
    }

    private Models.AlbumContextInfo ToContextInfo()
        => new(Album.Id, Album.Name, Album.Artist, Album.DirectoryPath, Album.MediaPoolId);
}
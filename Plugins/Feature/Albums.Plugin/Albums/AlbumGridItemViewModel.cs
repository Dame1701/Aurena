// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
using System.Windows.Input;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

internal class AlbumGridItemViewModel : ViewModelBase
{

    // Where an app-wide collection action (e.g. Export) sits in the album menu — the album's policy is that
    // these collection-wide actions lead the menu, above the album's own items. They carry no album order of
    // their own (they speak TrackCollection, not album), so the album assigns this slot.
    private const int CollectionActionOrder = 10;
    private readonly IAlbumArtworkCacheService _albumArtworkCache;
    private readonly IReadOnlyList<ICollectionContextAction> _collectionActions;
    private readonly IReadOnlyList<IAlbumContextAction> _contextActions;
    private readonly IFolderContentRemover _folderContentRemover;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IWorkflowEngine _workflowEngine;

    private Models.AlbumSnapshot _album;

    public AlbumGridItemViewModel(
        IAlbumArtworkCacheService albumArtworkCache,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        IEnumerable<IAlbumContextAction> contextActions,
        IEnumerable<ICollectionContextAction> collectionActions,
        IServiceScopeFactory scopeFactory,
        IWorkflowEngine workflowEngine,
        IFolderContentRemover folderContentRemover,
        Models.AlbumSnapshot album)
    {
        _mediaPoolService = mediaPoolService;
        _folderContentRemover = folderContentRemover;
        _albumArtworkCache = albumArtworkCache;
        _contextActions = contextActions.ToList();
        _collectionActions = collectionActions.ToList();
        _scopeFactory = scopeFactory;
        _workflowEngine = workflowEngine;
        AlbumIdAndService = new AlbumIdAndService(_albumArtworkCache, album.Id);

        _messageBus = messageBus;
        AlbumSelectedCommand = ReactiveCommand.Create(AlbumSelected);
        GetArtworkCommand = ReactiveCommand.CreateFromTask(GetArtwork);
        RescanAlbumCommand = ReactiveCommand.Create(RescanAlbum);
        AnalyseLoudnessCommand = ReactiveCommand.CreateFromTask(AnalyseLoudnessAsync);
        RevealLocationCommand = ReactiveCommand.Create(RevealLocation);
        DeleteAlbumCommand = ReactiveCommand.CreateFromTask(DeleteAlbum);
        ImportArtworkCommand = ReactiveCommand.CreateFromTask(ImportArtworkAsync);

        _album = album;
    }

    public Models.AlbumSnapshot Album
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

    /// <summary>
    ///     Everything contributed to this album's menu, from both extension points. The collection-level ones
    ///     are tested against the grid's own track-less snapshot, which is all their contract promises them.
    /// </summary>
    public IReadOnlyList<AlbumContextActionViewModel> ContextActions =>
    [
        .._contextActions
            .Where(a => a.CanExecute(ToContextInfo()))
            .Select(a => AlbumContextActionViewModel.For(a, ToContextInfo())),
        .._collectionActions
            .Where(a => a.CanExecute(Album))
            .Select(a => AlbumContextActionViewModel.For(a, CollectionActionOrder, HydrateForContextActionAsync))
    ];

    // Resolved from the snapshot's MediaPoolId at read time rather than a freeze-time value, so the path is
    // correct regardless of whether the publishing lane had a MediaPool attached when it froze the album.
    public string? ArtworkPath => _mediaPoolService.GetById(Album.MediaPoolId)?.RootPath is { } root
        ? FileTypes.GetArtworkStorePath(root, Album.Id)
        : null;

    public bool HasArtwork => ArtworkPath is not null;

    public string Name => Album.Name;

    public string Artist => Album.Artist;

    public AlbumIdAndService AlbumIdAndService { get; private set; }

    /// <summary>
    ///     Bumped once each time a rescan of this album completes; the artwork-flash overlay animates on the
    ///     change. A monotonic token (not a bool) so consecutive rescans each replay the flash. Callers marshal
    ///     onto the UI thread — see <see cref="FlashArtwork" />.
    /// </summary>
    public int FlashToken
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>
    ///     What the user has selected in the track list this view-model heads, read when a contributed menu
    ///     action runs rather than when the menu is built. Left null by the grid, whose tiles have no rows to
    ///     select; an empty result means the action works on the whole album.
    /// </summary>
    public Func<IReadOnlyCollection<TrackId>>? SelectedTrackIdsSource { get; set; }

    public ICommand AlbumSelectedCommand { get; }

    public ICommand GetArtworkCommand { get; }

    public ICommand RescanAlbumCommand { get; }

    public ICommand AnalyseLoudnessCommand { get; }

    public ICommand RevealLocationCommand { get; }

    public ICommand DeleteAlbumCommand { get; }

    public ICommand ImportArtworkCommand { get; }

    public Interaction<Unit, string?> ImportArtworkInteraction { get; } = new();

    public Func<Task<bool>>? ConfirmReplaceArtwork { get; set; }

    /// <summary>
    ///     The view-supplied delete confirmation, handed what the album's folder holds that the album does not
    ///     own so it can warn before anything is destroyed. Null in headless use, where the delete goes ahead
    ///     against the album's own files only.
    /// </summary>
    public Func<FolderContentReport, Task<DeleteCollectionOptions?>>? ConfirmDeleteAlbum { get; set; }

    // Acknowledges a completed rescan by pulsing the artwork. Must be called on the UI thread (the flash
    // token is bound into the visual tree); the bus subscribers that route rescan-completion here do so
    // inside OnUi, matching how ArtworkUpdated is dispatched.
    public void FlashArtwork() => FlashToken++;

    public void ArtworkUpdated()
    {
        if (ArtworkPath is { } artworkPath)
        {
            _albumArtworkCache.PreloadArtwork(Album.Id, artworkPath);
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
        _messageBus.PublishOpenCollection(Album);
    }

    private async Task GetArtwork()
    {
        var forceReplace = false;
        if (File.Exists(ArtworkPath) && ConfirmReplaceArtwork is not null)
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

        // The snapshot's MediaPoolId already resolves ArtworkPath to destPath; just refresh the view.
        ArtworkUpdated();
    }

    private void RescanAlbum()
    {
        _messageBus.Publish(new RescanAlbumRequestEvent(Album.Id));
    }

    // Deep-measure this one album, from its own menu — the same engine node the Scan tab's per-pool sweep
    // runs, scoped to this album and forced: an explicit request means "measure it now", where a sweep skips
    // what it has already done. Only the album id crosses into the workflow; the node re-derives the tracks
    // when it runs, so a replay after a restart still measures what the album holds then.
    //
    // Deliberately NOT on the media-library scan lane: the point of the action is a quick answer for one album
    // while the long library scan grinds on behind it, and claiming that lane would queue it behind the very
    // scan the user is stepping around. It takes a scan slot and runs alongside instead — the two analyses
    // measure different tracks, and the loudness store serialises its own writes, so overlapping costs only
    // CPU. The key it does take is this album's own, so a double-click can't measure it twice at once.
    //
    // Nothing here refreshes the UI: each measurement publishes TrackLoudnessChangedEvent and the open track
    // list updates the row in place.
    private async Task AnalyseLoudnessAsync() =>
        await _workflowEngine.SubmitAsync(new WorkflowDefinition(
            $"Analyse loudness — {Name}",
            [
                new WorkflowNodeDefinition(
                    ScopedLoudnessAnalysisNodeParameters.NodeName,
                    new ScopedLoudnessAnalysisNodeParameters(
                        AlbumFacetMapper.Source, Album.Id.ToString(), true))
            ],
            new WorkflowResourceKey($"analyse-loudness:{Album.Id}")));

    private void RevealLocation()
    {
        var path = _mediaPoolService.Resolve(Album.MediaPoolId, Album.DirectoryPath);
        FileUtilities.OpenFolder(path);
    }

    /// <summary>
    ///     Loads the album with its tracks for a collection-level contributor. The grid holds TRACK-LESS
    ///     summaries — its query includes only ArtistRef, and AlbumSelected publishes "the (track-less)
    ///     summary" for the detail view to hydrate on demand — so handing a contributor the grid's own
    ///     snapshot would offer it an empty album. Null when the album has been deleted since the menu opened.
    /// </summary>
    private async Task<CollectionContextInfo?> HydrateForContextActionAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var hydrated = await scope.ServiceProvider.GetRequiredService<IAlbumRepository>()
            .GetAlbumByIdReadOnlyAsync(Album.Id);

        return hydrated is null
            ? null
            : new CollectionContextInfo(
                Models.AlbumSnapshot.From(hydrated), hydrated.Artist,
                SelectedTrackIds: SelectedTrackIdsSource?.Invoke());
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
        DeleteCollectionOptions options;
        if (ConfirmDeleteAlbum is not null)
        {
            var result = await ConfirmDeleteAlbum(await InspectFolderAsync());
            if (result is null)
            {
                return;
            }

            options = result;
        }
        else
        {
            // No view to confirm with (headless): take the album's own files and leave anything else in the
            // folder standing — the half of the choice that cannot destroy someone else's content unasked.
            options = new DeleteCollectionOptions(FileDeletionScope.OwnedFilesOnly);
        }

        _messageBus.Publish(new DeleteAlbumRequestEvent(Album.Id, options.Scope));
    }

    // What the album's folder holds that the album does not own, for the confirmation to warn about. The grid
    // holds a track-less snapshot, so the album is re-read with its tracks to work out what is ours.
    private async Task<FolderContentReport> InspectFolderAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var album = await scope.ServiceProvider.GetRequiredService<IAlbumRepository>()
            .GetAlbumByIdReadOnlyAsync(Album.Id);
        if (album is null)
        {
            return FolderContentReport.Empty;
        }

        return await _folderContentRemover.InspectAsync(
            _mediaPoolService.Resolve(Album.MediaPoolId, Album.DirectoryPath),
            AlbumFileInventory.OwnedPaths(album, _mediaPoolService));
    }

    private Models.AlbumContextInfo ToContextInfo()
        => new(Album.Id, Album.Name, Album.Artist, Album.DirectoryPath, Album.MediaPoolId);
}
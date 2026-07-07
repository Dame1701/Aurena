// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Album.Plugin.Events;
using Album.Plugin.MediaScan;
using Album.Plugin.Search;
using Album.Plugin.Tools.MergeAlbum;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

internal sealed class AlbumMediaLibrary : IHostedService, ISearchIndexRebuilder, IMediaScanConsumer
{
    private readonly AlbumCache _cache;
    private readonly AlbumCommandHandler _commands;
    private readonly ILogger<AlbumMediaLibrary> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IPendingDeletesService _pendingDeletes;
    private readonly AlbumLibraryQueryService _queryService;
    private readonly Lock _scanLock = new();
    private readonly ITrackScanService _scanner;
    private readonly ISearchService _searchService;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private volatile bool _isRebuilding;
    private volatile ScannerState _state = ScannerState.Idle;

    public AlbumMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        ISearchService searchService,
        ITrackScanService scanner,
        IPendingDeletesService pendingDeletes,
        IMediaPoolService mediaPoolService,
        AlbumCache cache,
        AlbumCommandHandler commands,
        AlbumLibraryQueryService queryService,
        ILogger<AlbumMediaLibrary> logger)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;
        _searchService = searchService;
        _scanner = scanner;
        _pendingDeletes = pendingDeletes;
        _mediaPoolService = mediaPoolService;
        _cache = cache;
        _commands = commands;
        _queryService = queryService;

        _messageBus = messageBus;
        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync);
        _messageBus.SubscribeAsync<MediaLibrarySearchItemsEvent>(SearchItemsAsync);

        _messageBus.SubscribeAsync<RescanAlbumRequestEvent>(_commands.RescanAlbumAsync);
        _messageBus.SubscribeAsync<DeleteAlbumRequestEvent>(_commands.DeleteAlbumAsync);
        _messageBus.SubscribeAsync<AlbumRipCompletedEvent>(_commands.OnAlbumRipCompletedAsync);
        _messageBus.SubscribeAsync<AlbumMergeCompletedEvent>(_commands.OnAlbumMergeCompletedAsync);
        _messageBus.SubscribeAsync<SaveTrackTagsRequestedEvent>(_commands.SaveTagsAsync);
        _messageBus.Subscribe<AlbumAddedEvent>(_commands.OnAlbumAdded);
        _messageBus.Subscribe<AlbumUpdatedEvent>(_commands.OnAlbumUpdated);
        _messageBus.Subscribe<AlbumSortChangedEvent>(OnSortChanged);
    }

    public ScannerState State
    {
        get => _state;
        set => _state = value;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
        await albumRepository.BackfillGenreIndexAsync();
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await _pendingDeletes.ProcessAsync();

        // Prime the media-pool cache so later synchronous path resolution never blocks.
        await _mediaPoolService.GetAllAsync();

        // Build the search index before the grid loads. This is awaited inside StartAsync so the
        // startup splash stays up (and shows progress) until it finishes; it's a fast no-op when the
        // persisted index is already current, and resumes mid-build after a crash.
        await BuildIndexAsync(albumRepository, cancellationToken);

        _messageBus.Publish(new MediaLibraryRequestItemsEvent(Id));
    }

    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    public MediaLibraryId Id => MediaLibraryIds.AlbumMediaLibraryId;

    // --- IMediaScanConsumer ---
    // The album library is a ByDirectory consumer: the scan coordinator owns the single directory
    // walk across all plugins and hands this library each directory's audio files; the library scans
    // them into one album, commits, and reports each added/updated album back to the hub.

    public ScanMode Mode => ScanMode.ByDirectory;

    public IconDescriptor Icon => PackIconPhosphorIconsKind.VinylRecord;

    // Matches AlbumsPluginViewModel.PluginName so the Scan hub can order tallies by the tab order.
    public string PluginName => "Albums";

    public IReadOnlySet<string> FileExtensions => FileTypes.MusicExtensions;

    public async Task<IMediaScanSession> BeginScanAsync(
        IReadOnlyCollection<MediaPoolId> scannedPoolIds, CancellationToken ct)
    {
        bool skip;
        lock (_scanLock)
        {
            // A search-index rebuild owns the index; opt this scan out rather than corrupt it. The
            // coordinator still drives and disposes the returned session, which no-ops while skipped.
            skip = _isRebuilding;
            if (!skip)
            {
                State = ScannerState.ScanningMusic;
            }
        }

        if (skip)
        {
            return NoOpMediaScanSession.Instance;
        }

        try
        {
            return await AlbumScanSession.BeginAsync(
                _serviceScopeFactory, _scanner, _searchService, _messageBus, _mediaPoolService, _cache, _logger,
                scannedPoolIds, () => State = ScannerState.Idle);
        }
        catch
        {
            // The session never came into existence, so the coordinator can't dispose it back to Idle —
            // unwind the state we just set ourselves.
            State = ScannerState.Idle;
            throw;
        }
    }

    // Force a full re-index: wipe the persisted index, then run the same resumable build StartAsync
    // uses — which now finds every album absent and re-indexes it from the current database and current
    // indexing code. Skipped (not queued) if a scan or another rebuild is already running; the busy flag
    // also blocks a scan from starting mid-rebuild.
    public async Task RebuildAsync(CancellationToken cancellationToken)
    {
        lock (_scanLock)
        {
            if (State != ScannerState.Idle || _isRebuilding)
            {
                _logger.LogInformation("Search index rebuild skipped — library is busy");
                return;
            }

            _isRebuilding = true;
        }

        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

            _searchService.ClearIndex();
            await BuildIndexAsync(albumRepository, cancellationToken);
        }
        finally
        {
            lock (_scanLock)
            {
                _isRebuilding = false;
            }
        }
    }

    public string Label => "Albums";

    // Brings the persisted search index in line with the database. Walks the album ids in chunks and
    // indexes only those not already present, so a crash or force-quit mid-build simply resumes next
    // launch (per-batch commits are durable, index writes are idempotent per AlbumId). Progress is
    // reported over the FULL album count from the first chunk — no slow whole-index scan up front —
    // so the splash shows a moving percentage immediately; an already-complete index flies through
    // (every chunk is a handful of fast term seeks) and reports 100% without re-indexing anything.
    private async Task BuildIndexAsync(IAlbumRepository albumRepository, CancellationToken cancellationToken)
    {
        // Immediate feedback before the album-id query so the splash never looks frozen on the
        // previous "Starting…" message. Total == 0 means "preparing".
        _messageBus.Publish(new LibraryIndexingProgressEvent(0, 0));

        var dbIds = await albumRepository.GetAllAlbumIdsAsync();
        if (dbIds.Count == 0)
        {
            return;
        }

        const int indexChunkSize = 500;
        var indexedCount = 0;
        var processed = 0;
        _messageBus.Publish(new LibraryIndexingProgressEvent(processed, dbIds.Count));

        foreach (var chunk in dbIds.Chunk(indexChunkSize))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var alreadyIndexed = _searchService.GetIndexedAlbumIds(chunk);
            var toIndex = chunk.Where(id => !alreadyIndexed.Contains(id)).ToList();

            if (toIndex.Count > 0)
            {
                var albums = await albumRepository.GetAlbumsByIdsWithTracksAsync(toIndex);
                AlbumSearchIndexing.Index(_searchService, albums);
                indexedCount += albums.Count;
            }

            processed += chunk.Length;
            _messageBus.Publish(new LibraryIndexingProgressEvent(processed, dbIds.Count));
        }

        if (indexedCount > 0)
        {
            _logger.LogInformation("Search index build complete — {Count} album(s) indexed", indexedCount);
        }
    }

    // The grid-load and search bodies live in AlbumLibraryQueryService; the library keeps the
    // subscriptions and owns the scanner-state transitions around a load (LoadingAlbumsFromDb gates a
    // concurrent rebuild) so the read path itself stays state-free.
    private async Task RequestItemsAsync(MediaLibraryRequestItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        State = ScannerState.LoadingAlbumsFromDb;
        try
        {
            await _queryService.LoadAsync();
        }
        finally
        {
            State = ScannerState.Idle;
        }
    }

    private Task SearchItemsAsync(MediaLibrarySearchItemsEvent e)
        => e.Id != Id ? Task.CompletedTask : _queryService.SearchAsync(e.SearchTerms);

    private void OnSortChanged(AlbumSortChangedEvent e)
    {
        _queryService.UpdateSortPreferences(e.SortMode, e.SortDescending);
    }
}
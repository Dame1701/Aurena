// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Search;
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

namespace Albums.Plugin.Albums;

internal sealed class AlbumMediaLibrary : IHostedService, ISearchIndexRebuilder, IMediaScanConsumer
{
    private readonly AlbumCache _cache;
    private readonly AlbumSearchIndexBuilder _indexBuilder;
    private readonly ILogger<AlbumMediaLibrary> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IPendingFolderDeletes _pendingFolderDeletes;
    private readonly AlbumLibraryQueryService _queryService;
    private readonly Lock _scanLock = new();
    private readonly AlbumScanSessionFactory _sessionFactory;
    private readonly IAlbumSearchIndex _searchService;
    private readonly IServiceScopeFactory _serviceScopeFactory;

    // In-flight activities, all guarded by _scanLock. Counters rather than one shared state slot: a grid
    // load and a scan can overlap, and whichever finishes first must not declare the library idle while the
    // other is still running.
    private int _activeLoads;
    private int _activeScans;
    private bool _isRebuilding;

    public AlbumMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        IAlbumSearchIndex searchService,
        AlbumScanSessionFactory sessionFactory,
        IPendingFolderDeletes pendingDeletes,
        IMediaPoolService mediaPoolService,
        AlbumCache cache,
        AlbumCommandHandler commands,
        AlbumSearchIndexBuilder indexBuilder,
        AlbumLibraryQueryService queryService,
        ILogger<AlbumMediaLibrary> logger)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;
        _searchService = searchService;
        _sessionFactory = sessionFactory;
        _pendingFolderDeletes = pendingDeletes;
        _mediaPoolService = mediaPoolService;
        _cache = cache;
        _indexBuilder = indexBuilder;
        _queryService = queryService;

        _messageBus = messageBus;
        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync);

        _messageBus.SubscribeAsync<RescanAlbumRequestEvent>(commands.RescanAlbumAsync);
        _messageBus.SubscribeAsync<DeleteAlbumRequestEvent>(commands.DeleteAlbumAsync);
        _messageBus.SubscribeAsync<MediaPoolRemovedEvent>(commands.RemovePoolAsync);
        _messageBus.SubscribeAsync<AlbumRipCompletedEvent>(commands.OnAlbumRipCompletedAsync);
        _messageBus.SubscribeAsync<AlbumMergeCompletedEvent>(commands.OnAlbumMergeCompletedAsync);
        _messageBus.Subscribe<AlbumRemovedEvent>(commands.OnAlbumRemoved);
        _messageBus.Subscribe<TracksRemovedEvent>(commands.OnTracksRemoved);
        _messageBus.Subscribe<AlbumAddedEvent>(commands.OnAlbumAdded);
        _messageBus.Subscribe<AlbumUpdatedEvent>(commands.OnAlbumUpdated);
        _messageBus.Subscribe<AlbumSortChangedEvent>(OnSortChanged);
    }

    internal bool IsBusy
    {
        get
        {
            lock (_scanLock)
            {
                return _activeLoads > 0 || _activeScans > 0 || _isRebuilding;
            }
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var albumReader = scope.ServiceProvider.GetRequiredService<IAlbumReader>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
        await scope.ServiceProvider.GetRequiredService<IAlbumWriter>().BackfillGenreIndexAsync();
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await _pendingFolderDeletes.ProcessAsync(path => IsLiveAlbumFolderAsync(albumReader, path));

        // Prime the media-pool cache so later synchronous path resolution never blocks.
        await _mediaPoolService.GetAllAsync();

        // Build the search index before the grid loads. This is awaited inside StartAsync so the
        // startup splash stays up (and shows progress) until it finishes; it's a fast no-op when the
        // persisted index is already current, and resumes mid-build after a crash.
        await _indexBuilder.BuildAsync(albumReader, cancellationToken);

        _messageBus.PublishLatest(new MediaLibraryRequestItemsEvent(Id), Id);
    }

    // True when a live album row occupies this absolute folder, so a queued delete must not touch it.
    private async Task<bool> IsLiveAlbumFolderAsync(IAlbumReader albumReader, string absolutePath)
    {
        foreach (var pool in await _mediaPoolService.GetAllAsync())
        {
            var relative = Path.GetRelativePath(pool.RootPath, absolutePath);
            if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            {
                continue;
            }

            return await albumReader.FindAlbumByLocationReadOnlyAsync(pool.Id, pool.ToRelative(absolutePath)) is not null;
        }

        return false;
    }

    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    public MediaLibraryId Id => MediaLibraryIds.AlbumMediaLibraryId;

    // --- IMediaScanConsumer ---
    // The album library is a ByDirectory consumer: the scan coordinator owns the single directory
    // walk across all plugins and hands this library each directory's audio files; the library scans
    // them into one album, commits, and reports each added/updated album back to the hub.

    public IconDescriptor Icon => PackIconPhosphorIconsKind.VinylRecord;

    // The same tab name as the grid, so the Scan hub can order tallies by the tab order.
    public string PluginName => AlbumsTab.Name;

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
                _activeScans++;
            }
        }

        if (skip)
        {
            return NoOpMediaScanSession.Instance;
        }

        try
        {
            return await _sessionFactory.BeginAsync(scannedPoolIds, EndScan);
        }
        catch
        {
            // The session never came into existence, so the coordinator can't dispose it — end the scan
            // we just counted ourselves.
            EndScan();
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
            if (_activeLoads > 0 || _activeScans > 0 || _isRebuilding)
            {
                _logger.LogInformation("Search index rebuild skipped — library is busy");
                return;
            }

            _isRebuilding = true;
        }

        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumReader = scope.ServiceProvider.GetRequiredService<IAlbumReader>();

            _searchService.ClearIndex();
            await _indexBuilder.BuildAsync(albumReader, cancellationToken);
        }
        finally
        {
            lock (_scanLock)
            {
                _isRebuilding = false;
            }
        }
    }

    public string Label => AlbumsTab.Name;

    // The grid-load and search bodies live in AlbumLibraryQueryService; the library keeps the
    // subscriptions and counts a load as in-flight work (it gates a concurrent rebuild) so the read path itself stays state-free.
    private async Task RequestItemsAsync(MediaLibraryRequestItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        lock (_scanLock)
        {
            _activeLoads++;
        }

        try
        {
            await _queryService.LoadAsync();
        }
        finally
        {
            lock (_scanLock)
            {
                _activeLoads--;
            }
        }
    }

    private void EndScan()
    {
        lock (_scanLock)
        {
            _activeScans--;
        }
    }

    private void OnSortChanged(AlbumSortChangedEvent e)
    {
        _queryService.UpdateSortPreferences(e.SortMode, e.SortDescending);
    }
}
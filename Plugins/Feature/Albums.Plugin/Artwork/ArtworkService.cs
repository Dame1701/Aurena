// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Albums.Plugin.Artwork.Sources;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Artwork;

internal sealed class ArtworkService : IArtworkService
{
    private readonly ILogger<ArtworkService> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ISidecarService _sidecarService;
    private readonly IReadOnlyList<ICoverArtSource> _sources;

    // The sources are asked in the order given, so the most exact comes first and the album's own folder last.
    public ArtworkService(IEnumerable<ICoverArtSource> sources,
        IServiceScopeFactory scopeFactory,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        ISidecarService sidecarService,
        ILogger<ArtworkService> logger)
    {
        _sources = [.. sources];
        _logger = logger;
        _mediaPoolService = mediaPoolService;
        _messageBus = messageBus;
        _scopeFactory = scopeFactory;
        _sidecarService = sidecarService;
    }

    public async Task RetrieveAllArtwork(ImmutableArray<MediaPoolId> poolIds,
        IProgress<ArtworkScanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumReader>();

        var poolMap = await BuildPoolMapAsync();

        // Empty (or default) means library-wide — the Album tab's manual sweep. A library scan passes the pools
        // it walked, so a partial scan only fetches art for those and never touches pools it never scanned.
        var poolFilter = poolIds.IsDefaultOrEmpty ? null : poolIds.ToHashSet();

        var allAlbums = await albumRepository.GetAllAlbumsAsync();
        var pending = allAlbums
            .Where(a => poolFilter is null || poolFilter.Contains(a.MediaPoolId))
            .Select(a => (album: a, pool: poolMap.GetValueOrDefault(a.MediaPoolId)))
            .Where(x => x.pool is not null
                        // Skip a stale album inside an excluded folder (a podcast download area), the same way the
                        // file scan does — a manual sweep runs without the scan that would otherwise prune it.
                        && !MediaScanExclusion.IsExcluded(x.pool.RootPath, x.album.DirectoryPath)
                        && !File.Exists(FileTypes.GetArtworkStorePath(x.pool.RootPath, x.album.Id)))
            // Grouped by pool so each pool's albums are contiguous — the sweep then announces one per-pool signal
            // as it crosses into each pool, which the Scan tab uses to breathe that pool's artwork toggle.
            .OrderBy(x => x.album.MediaPoolId.ToString(), StringComparer.Ordinal)
            .ToList();

        _logger.LogInformation("Starting artwork retrieval — {Count} albums need artwork", pending.Count);

        // Surface each successfully-illustrated album as an "Artwork" row in its pool's Scan-tab found list — the
        // artwork analogue of the scanner's New/Updated and the loudness pass's Analysed rows. Reuses the generic
        // found event (the hub routes it by pool and tags it), so the host still names no artwork concept.
        void AnnounceIllustrated(Models.Album a)
        {
            _messageBus.Publish(new MediaScanItemFoundEvent(
                MediaLibraryIds.AlbumMediaLibraryId, a.MediaPoolId, a.Name, a.Artist, a.DirectoryPath,
                MediaScanItemStatus.Illustrated));
        }

        var current = 0;
        MediaPoolId? activePool = null;
        foreach (var (album, pool) in pending)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            // Crossed into a new pool: pulse its artwork toggle for the duration of its albums (the post-scan
            // analogue of MediaScanPoolStartedEvent). Only pools with albums needing art are ever announced, so a
            // retro-only pool's toggle never breathes even though it carries one.
            if (album.MediaPoolId != activePool)
            {
                activePool = album.MediaPoolId;
                _messageBus.Publish(new PostScanStepPoolStartedEvent(ArtworkPostScanContributor.StepId, album.MediaPoolId));
            }

            progress?.Report(new ArtworkScanProgress(++current, pending.Count, album.Artist, album.Name));

            try
            {
                if (await FindArtworkAsync(album, pool!, cancellationToken))
                {
                    Announce(album, pool!);
                    AnnounceIllustrated(album);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve artwork for '{Album}' by '{Artist}'",
                    album.Name, album.Artist);
            }
        }
    }

    public async Task<bool> GetArtwork(Models.Album album, CancellationToken cancellationToken = default)
    {
        var poolMap = await BuildPoolMapAsync();
        if (!poolMap.TryGetValue(album.MediaPoolId, out var pool))
        {
            return false;
        }

        if (!await FindArtworkAsync(album, pool, cancellationToken))
        {
            return false;
        }

        Announce(album, pool);
        return true;
    }

    public async Task ProvideArtworkAsync(AlbumId albumId, bool replaceExisting)
    {
        using var scope = _scopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumReader>();

        var album = await albumRepository.GetAlbumByIdReadOnlyAsync(albumId);
        if (album is null)
        {
            return;
        }

        var poolMap = await BuildPoolMapAsync();
        if (!poolMap.TryGetValue(album.MediaPoolId, out var pool))
        {
            return;
        }

        // Already illustrated and not asked to redo it: just re-announce so any view that lost it repaints.
        if (File.Exists(FileTypes.GetArtworkStorePath(pool.RootPath, album.Id)) && !replaceExisting)
        {
            Announce(album, pool);
            return;
        }

        if (await FindArtworkAsync(album, pool, CancellationToken.None))
        {
            Announce(album, pool);
        }
    }

    // Asks each cover-art source in turn (online first, the album's own folder last) and stores the first image
    // it is given in the pool's artwork store. Every entry point goes through here, so they cannot disagree about
    // where art may come from.
    private async Task<bool> FindArtworkAsync(Models.Album album, MediaPool pool, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.Combine(pool.RootPath, FileTypes.ArtworkStoreName));

        var query = await BuildQueryAsync(album, ResolveAbsoluteDir(album, pool.RootPath));
        foreach (var source in _sources)
        {
            if (await source.FindAsync(query, cancellationToken) is { } image)
            {
                await File.WriteAllBytesAsync(FileTypes.GetArtworkStorePath(pool.RootPath, album.Id), image,
                    cancellationToken);
                return true;
            }
        }

        return false;
    }

    private async Task<CoverArtQuery> BuildQueryAsync(Models.Album album, string albumDirectory)
    {
        var sidecar = await _sidecarService.ReadAlbumAsync(albumDirectory);
        return CoverArtQuery.For(album.Name, album.Artist, albumDirectory, sidecar?.MbReleaseId,
            album.MbReleaseGroupId);
    }

    // Announces the album's new art. Attaches the pool the album already lives in (its track FilePaths stay
    // pool-relative) so the snapshot's ArtworkPath resolves.
    private void Announce(Models.Album album, MediaPool pool)
    {
        album.MediaPool = pool;
        _messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(album)));
    }

    private async Task<Dictionary<MediaPoolId, MediaPool>> BuildPoolMapAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        return pools.ToDictionary(p => p.Id);
    }

    private static string ResolveAbsoluteDir(Models.Album album, string poolRootPath)
    {
        if (string.IsNullOrEmpty(album.DirectoryPath))
        {
            return poolRootPath;
        }

        return FileUtilities.ToAbsolutePath(poolRootPath, album.DirectoryPath);
    }
}

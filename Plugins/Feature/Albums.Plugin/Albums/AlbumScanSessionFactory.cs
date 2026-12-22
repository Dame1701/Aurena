// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Search;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Albums;

// Opens an album scan: the DI scope with its repository and unit of work, and a snapshot of the pools the run
// walks. Holds the collaborators every session needs, so the library that gates scans passes only what varies
// per scan -- which pools, and what to do when it ends.
internal sealed class AlbumScanSessionFactory(
    IServiceScopeFactory scopeFactory,
    ITrackScanService scanner,
    IAlbumSearchIndex searchService,
    IMemoryMessageBus messageBus,
    IMediaPoolService mediaPoolService,
    ILogger<AlbumScanSessionFactory> logger)
{
    // The caller owns the returned session and must dispose it; onCompleted runs on dispose (the library
    // resets its scanner state through it).
    public async Task<AlbumScanSession> BeginAsync(IReadOnlyCollection<MediaPoolId> scannedPoolIds, Action onCompleted)
    {
        var scope = ScanScope<AlbumContext>.Open(scopeFactory);
        try
        {
            var reader = scope.Services.GetRequiredService<IAlbumReader>();
            var writer = scope.Services.GetRequiredService<IAlbumWriter>();
            // Only the pools this run actually walks are in scope for pruning -- a pool the caller didn't
            // select is left untouched rather than reconciled against disk on a partial scan.
            var pools = (await mediaPoolService.GetAllAsync())
                .Where(p => scannedPoolIds.Contains(p.Id))
                .Where(p => Directory.Exists(p.RootPath))
                .ToList();

            return new AlbumScanSession(
                scope, reader, writer, pools, scanner, searchService, messageBus, logger, onCompleted);
        }
        catch
        {
            await scope.DisposeAsync();
            throw;
        }
    }
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Events;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Artwork;

// Listens for "get artwork for this album" requests (the grid item's menu) and hands them to the artwork
// service. A failed request is logged and dropped: the handler runs on the bus's lane, and a throw from it
// would escape there rather than reach whoever asked.
internal sealed class AlbumArtworkRequestHandler(
    IMemoryMessageBus messageBus, IArtworkService artworkService, ILogger<AlbumArtworkRequestHandler> logger)
    : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        messageBus.SubscribeAsync<AlbumArtworkRequestEvent>(OnArtworkRequestedAsync);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task OnArtworkRequestedAsync(AlbumArtworkRequestEvent e)
    {
        try
        {
            await artworkService.ProvideArtworkAsync(e.Id, e.ForceReplace);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to provide artwork for album {AlbumId}", e.Id);
        }
    }
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Albums;

// Reports how many album tracks a pool holds, so the media-pool delete confirmation can tell the user what a
// hard cascade will remove. Read-only — the prune itself runs off MediaPoolRemovedEvent in AlbumCommandHandler.
internal sealed class AlbumPoolContentContributor(IServiceScopeFactory serviceScopeFactory)
    : IPoolContentContributor
{
    public async Task<int> CountTracksInPoolAsync(MediaPoolId poolId)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        return await repository.CountTracksInPoolAsync(poolId);
    }
}

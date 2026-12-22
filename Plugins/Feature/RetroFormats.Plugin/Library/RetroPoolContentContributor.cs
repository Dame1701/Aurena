// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.Library;

// Reports how many retro subsongs a pool holds, so the media-pool delete confirmation can total it. Read-only
// — the prune itself runs off MediaPoolRemovedEvent in RetroMediaLibrary.
internal sealed class RetroPoolContentContributor(IServiceScopeFactory serviceScopeFactory)
    : IPoolContentContributor
{
    public async Task<int> CountTracksInPoolAsync(MediaPoolId poolId)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<RetroRepository>();
        return await repository.CountTracksInPoolAsync(poolId);
    }
}
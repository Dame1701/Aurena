// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.Playback;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.Data.Services;

// Load/upsert a remote client's saved play queue over Aud_RemotePlayQueue, one row per user.
internal sealed class RemotePlayQueueStore(IServiceScopeFactory scopeFactory) : IRemotePlayQueueStore
{
    public async Task<RemotePlayQueue?> LoadAsync(string username)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();
        return await context.RemotePlayQueues.AsNoTracking().FirstOrDefaultAsync(q => q.Username == username);
    }

    public async Task SaveAsync(RemotePlayQueue queue)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();

        var existing = await context.RemotePlayQueues.FindAsync(queue.Username);
        if (existing is null)
        {
            context.RemotePlayQueues.Add(queue);
        }
        else
        {
            existing.TrackIds = queue.TrackIds;
            existing.CurrentTrackId = queue.CurrentTrackId;
            existing.PositionMs = queue.PositionMs;
            existing.ChangedBy = queue.ChangedBy;
            existing.ChangedUtc = queue.ChangedUtc;
        }

        await context.SaveChangesAsync();
    }
}
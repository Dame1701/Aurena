// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.Playback;
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.Data.Services;

// Load/replace the persisted "Up Next" queue over Aud_PlayQueueEntry. Replace-whole-queue keeps the table a
// faithful mirror of the live queue in one transaction, so it never holds a partial or reordered set — the
// queue is small and rewritten as a unit, so reconciling by id would only add complexity for no benefit.
internal sealed class PlayQueueStore(IServiceScopeFactory scopeFactory) : IPlayQueueStore
{
    public async Task<IReadOnlyList<PlayQueueEntry>> LoadAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();
        return await context.PlayQueueEntries
            .AsNoTracking()
            .OrderBy(e => e.Position)
            .ToListAsync();
    }

    public async Task ReplaceAsync(IReadOnlyList<PlayQueueEntry> orderedEntries)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();

        await context.PlayQueueEntries.ExecuteDeleteAsync();
        for (var i = 0; i < orderedEntries.Count; i++)
        {
            orderedEntries[i].Position = i;
            context.PlayQueueEntries.Add(orderedEntries[i]);
        }

        await context.SaveChangesAsync();
    }
}

// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Retry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.Retry;

// Persists queued retries to Aur_PendingRetry. Enqueue is idempotent on (Kind, TargetId): a target that
// is already queued just has its error refreshed rather than duplicated, so repeatedly failing the same
// entity doesn't grow the table.
internal sealed class RetryQueue(IServiceScopeFactory scopeFactory) : IRetryQueue
{
    public async Task EnqueueAsync(
        string kind, string targetId, string? error = null, CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();

        var existing = await context.PendingRetries
            .FirstOrDefaultAsync(x => x.Kind == kind && x.TargetId == targetId, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            context.PendingRetries.Add(new PendingRetry
            {
                Id = Guid.NewGuid(),
                Kind = kind,
                TargetId = targetId,
                Attempts = 0,
                CreatedUtc = DateTime.UtcNow,
                LastError = error
            });
        }
        else
        {
            existing.LastError = error;
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // A concurrent enqueue of the same (Kind, TargetId) won the unique index race; the entry is
            // already queued, which is exactly the desired state, so the duplicate is safe to ignore.
        }
    }
}

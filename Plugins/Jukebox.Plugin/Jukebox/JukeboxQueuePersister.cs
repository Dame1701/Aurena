// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Jukebox;
using Aurena.Infrastructure.Data;
using Jukebox.Plugin.Data.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jukebox.Plugin.Jukebox;

// Owns all queue durability: schema migration, restore-on-start, and the single serialized writer.
// Mutations signal (non-blocking, coalescing) and one worker drains the signal and writes the whole
// queue, so writes never overlap or reorder. The snapshot is produced by the caller under the queue
// lock via the supplied provider.
internal sealed class JukeboxQueuePersister(
    IServiceScopeFactory scopeFactory,
    Func<IReadOnlyList<JukeboxEntry>> snapshotProvider,
    ILogger logger)
{
    private readonly CancellationTokenSource _shutdown = new();

    // Coalescing: at most one pending signal, so a burst of changes collapses into one write of the
    // latest snapshot.
    private readonly SemaphoreSlim _signal = new(0, 1);
    private Task? _worker;

    public async Task EnsureSchemaAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<JukeboxContext>();
        await context.Database.MigrateAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<JukeboxEntry>> LoadAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IJukeboxRepository>();
        return await repo.LoadQueueAsync();
    }

    public void Start()
    {
        _worker = Task.Run(() => RunAsync(_shutdown.Token), CancellationToken.None);
    }

    public async Task StopAsync()
    {
        // Stop the worker, then guarantee the very latest state is written on a clean exit — so the
        // only loss window is a hard crash, never an orderly shutdown.
        await _shutdown.CancelAsync();
        if (_worker is not null)
        {
            try
            {
                await _worker;
            }
            catch (OperationCanceledException)
            {
            }
        }

        await PersistOnceAsync();
    }

    // Signals the worker that state changed. Non-blocking and safe to call under the queue lock or
    // from the audio thread — it never touches the database.
    public void MarkDirty()
    {
        if (_signal.CurrentCount != 0)
        {
            return;
        }

        try
        {
            _signal.Release();
        }
        catch (SemaphoreFullException)
        {
            // Already signalled by a concurrent caller — nothing to do.
        }
    }

    // Single serialized writer: one task drains the signal, so persists never overlap or reorder.
    // Failures are logged and retried on the next signal — never swallowed.
    private async Task RunAsync(CancellationToken shutdown)
    {
        while (!shutdown.IsCancellationRequested)
        {
            try
            {
                await _signal.WaitAsync(shutdown);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await PersistOnceAsync();
        }
    }

    private async Task PersistOnceAsync()
    {
        var snapshot = snapshotProvider();

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var repo = scope.ServiceProvider.GetRequiredService<IJukeboxRepository>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<JukeboxContext>>();
            await repo.ReplaceQueueAsync(snapshot);
            await unitOfWork.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to persist jukebox queue");
        }
    }
}

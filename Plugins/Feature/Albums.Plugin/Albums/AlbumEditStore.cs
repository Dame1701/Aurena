// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.Metadata;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

internal sealed class AlbumEditStore(
    ISidecarService sidecarService,
    IServiceScopeFactory scopeFactory,
    IMemoryMessageBus messageBus,
    ILogger<AlbumEditStore> logger) : IAlbumEditStore
{
    public Task UpdateTrackFilePathsAsync(IReadOnlyDictionary<TrackId, string> newRelativePaths,
        CancellationToken ct = default)
    {
        return WithWriterAsync(async (writer, unitOfWork) =>
        {
            await writer.UpdateTrackFilePathsAsync(newRelativePaths);
            await unitOfWork.SaveChangesAsync(ct);
        });
    }

    public async Task<Guid?> GetAlbumVersionAsync(AlbumId albumId)
    {
        using var scope = scopeFactory.CreateScope();
        var reader = scope.ServiceProvider.GetRequiredService<IAlbumReader>();
        return await reader.GetAlbumVersionAsync(albumId);
    }

    public async Task<AlbumUpdateOutcome> SaveAlbumEditAsync(
        AlbumId albumId,
        string name,
        string artist,
        uint year,
        IReadOnlyList<string> absoluteTrackPaths,
        IReadOnlyList<TrackDetailUpdate> trackUpdates,
        IReadOnlyDictionary<TrackId, string>? newRelativePaths = null,
        Guid expectedVersion = default,
        string? directoryPath = null,
        CancellationToken ct = default)
    {
        var aggregated = await sidecarService.AggregateGenresAsync(absoluteTrackPaths, ct);

        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAlbumWriter>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
        var album = await repo.GetTrackedAlbumByIdAsync(albumId);
        if (album is null)
        {
            return AlbumUpdateOutcome.NotFound;
        }

        album.Name = name;
        album.Artist = artist;
        album.Year = year;
        if (!string.IsNullOrEmpty(directoryPath))
        {
            album.DirectoryPath = directoryPath;
        }

        if (aggregated.Count > 0)
        {
            album.Genres = [..aggregated];
        }

        // Stage the track edits on the same context (the album's tracks are already loaded and tracked by
        // GetTrackedAlbumByIdAsync), so the album row, its tracks and their moved paths persist in one SaveChanges
        // — one transaction — rather than the album plus N per-track commits. The album concurrency check
        // then gates the entire edit: a conflict rolls every staged change back together.
        foreach (var update in trackUpdates)
        {
            await repo.UpdateTrackDetailsAsync(
                update.TrackId, update.Name, update.Index, update.DiscNumber, update.MbRecordingId);
        }

        if (newRelativePaths is { Count: > 0 })
        {
            await repo.UpdateTrackFilePathsAsync(newRelativePaths);
        }

        // Staged last, once the track edits are in: the version stamp looks at every row of the album, so a
        // track-only edit still moves it on. The check runs against the version the editor loaded, so a change
        // committed during the edit session is rejected rather than silently overwritten.
        await repo.StageEditAsync(album, expectedVersion);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(album)));
            return AlbumUpdateOutcome.Updated;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The store wins: reconcile the cache/UI to the current row and report the conflict so the
            // editor can warn the user. Re-read in a fresh scope (the failed save's context is poisoned).
            await ReconcileAlbumAsync(albumId);
            logger.LogWarning("Concurrent change to album {Id}; update rejected and reloaded", albumId);
            return AlbumUpdateOutcome.Conflict;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to save album edit for {Id}", albumId);
            return AlbumUpdateOutcome.Failed;
        }
    }

    private async Task ReconcileAlbumAsync(AlbumId albumId)
    {
        using var scope = scopeFactory.CreateScope();
        var reader = scope.ServiceProvider.GetRequiredService<IAlbumReader>();
        var current = await reader.GetAlbumByIdReadOnlyAsync(albumId);
        if (current is not null)
        {
            messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(current)));
        }
    }

    private async Task WithWriterAsync(Func<IAlbumWriter, IUnitOfWork<AlbumContext>, Task> work)
    {
        using var scope = scopeFactory.CreateScope();
        var writer = scope.ServiceProvider.GetRequiredService<IAlbumWriter>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
        await work(writer, unitOfWork);
    }
}

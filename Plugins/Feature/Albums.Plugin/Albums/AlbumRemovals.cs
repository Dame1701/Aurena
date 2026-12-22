// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

// The one way an album leaving the library is announced. A remover does its database work and calls
// PublishAlbumsRemoved; the album lane (AlbumCommandHandler.OnAlbumRemoved / OnTracksRemoved) drops the
// cache and search-index entries in response, so no remover — scan thread, workflow node or handler —
// writes that shared state itself, and none can forget a step.
internal static class AlbumRemovals
{
    // Keeps a whole-pool TracksRemovedEvent under SQLite's WHERE-IN parameter ceiling in its consumers: a
    // pool purge can carry far more ids than a single album delete ever did.
    private const int TrackRemovalBatchSize = 500;

    public static void PublishAlbumsRemoved(
        this IMemoryMessageBus messageBus, IEnumerable<AlbumId> albumIds, IReadOnlyCollection<TrackId> removedTrackIds)
    {
        foreach (var albumId in albumIds)
        {
            messageBus.Publish(new AlbumRemovedEvent(albumId));
        }

        messageBus.PublishTracksRemoved(removedTrackIds);
    }

    public static void PublishTracksRemoved(
        this IMemoryMessageBus messageBus, IReadOnlyCollection<TrackId> removedTrackIds)
    {
        foreach (var batch in removedTrackIds.Chunk(TrackRemovalBatchSize))
        {
            messageBus.Publish(new TracksRemovedEvent([..batch]));
        }
    }

    // TracksRemovedEvent carries track ids and no album, so nothing holding an album by identity — the
    // hydration cache, the open track list — learns from it that the album's track set shrank. An album
    // that lost tracks therefore says so the way a scan announces added ones: with AlbumUpdatedEvent.
    public static async Task PublishAlbumTrimmedAsync(
        this IMemoryMessageBus messageBus, IAlbumReader repository, AlbumId albumId, MediaPool? pool)
    {
        if (await repository.GetAlbumByIdReadOnlyAsync(albumId) is not { } trimmed)
        {
            return;
        }

        trimmed.MediaPool = pool;
        messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(trimmed)));
    }
}

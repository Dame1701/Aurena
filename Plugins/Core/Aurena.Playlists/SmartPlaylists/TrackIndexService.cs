// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;
using Aurena.Playlists.Data.Models;
using Aurena.Playlists.Data.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Playlists.SmartPlaylists;

// The write side of the facet read model. Suppliers push already-conformed TrackFacets here; this
// service owns the index tables. Each upsert rebuilds the track's genre rows so the multi-valued genre
// stays in step with the pushed facts, and seeds the Rating facet from the kernel rating store (the
// source of truth) so a rating set before the row existed — when RatingFacetSync's UPDATE matched no
// row — lands on (re-)index. A singleton over scoped contexts, like RatingService.
internal sealed class TrackIndexService(IServiceScopeFactory scopeFactory, IRatingService ratingService) : ITrackIndex
{
    public async Task UpsertAsync(IReadOnlyList<TrackFacets> facets, CancellationToken cancellationToken = default)
    {
        if (facets.Count == 0)
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();

        // Load the existing index and genre rows for the whole batch in one query each (grouped by source
        // so the key filter stays a simple SourceId + TrackId-IN), rather than a FindAsync and a genre
        // read per facet — the old per-facet round-trips dominated a full-library re-index.
        foreach (var group in facets.GroupBy(f => f.SourceId))
        {
            var sourceId = group.Key;
            var trackIds = group.Select(f => f.TrackId).ToList();

            var existingIndex = await context.TrackIndex
                .Where(x => x.SourceId == sourceId && trackIds.Contains(x.TrackId))
                .ToDictionaryAsync(x => x.TrackId, cancellationToken)
                .ConfigureAwait(false);

            var existingGenres = (await context.TrackGenres
                    .Where(g => g.SourceId == sourceId && trackIds.Contains(g.TrackId))
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false))
                .GroupBy(g => g.TrackId)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<TrackGenreEntity>)g.ToList());

            foreach (var facet in group)
            {
                // Seed/refresh the rating facet from the kernel store on every (re-)index; cheap in-memory
                // cache read. Keeps a rating set while the row was absent from being lost.
                var rating = ratingService.GetRating(facet.SourceId, facet.TrackId);

                if (existingIndex.TryGetValue(facet.TrackId, out var existing))
                {
                    existing.Name = facet.Name;
                    existing.AlbumName = facet.AlbumName;
                    existing.ArtistName = facet.ArtistName;
                    existing.ArtistId = facet.ArtistId;
                    existing.DurationTicks = facet.Duration.Ticks;
                    existing.DateAddedUtc = facet.DateAddedUtc;
                    existing.TrackType = facet.TrackType;
                    existing.Rating = rating;
                }
                else
                {
                    context.TrackIndex.Add(ToEntity(facet, rating));
                }

                SyncGenres(context, facet,
                    existingGenres.TryGetValue(facet.TrackId, out var rows) ? rows : []);
            }
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RemoveAsync(
        string sourceId, IReadOnlyList<TrackId> trackIds, CancellationToken cancellationToken = default)
    {
        if (trackIds.Count == 0)
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();

        // ExecuteDelete runs immediately as its own statement (outside the change tracker), so the index
        // and genre deletes would otherwise be two separate transactions — a crash between them could
        // leave orphan genre rows. Wrap both in one transaction so the removal is all-or-nothing.
        await using var transaction = await context.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        await context.TrackIndex
            .Where(x => x.SourceId == sourceId && trackIds.Contains(x.TrackId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        await context.TrackGenres
            .Where(x => x.SourceId == sourceId && trackIds.Contains(x.TrackId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> CountAsync(string sourceId, CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();
        return await context.TrackIndex
            .CountAsync(x => x.SourceId == sourceId, cancellationToken)
            .ConfigureAwait(false);
    }

    // Reconcile a track's genre rows to its pushed set, touching only the difference: an unchanged set
    // (the common re-scan case) produces no writes, where the old unconditional delete-all + re-insert
    // rewrote every genre row on every upsert. Genres are trimmed and de-duplicated case-insensitively,
    // and an existing row whose casing differs from the pushed value is left as-is rather than churned.
    private static void SyncGenres(
        PlaylistContext context, TrackFacets facet, IReadOnlyList<TrackGenreEntity> existing)
    {
        var desired = facet.Genres
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .Select(g => g.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        context.TrackGenres.RemoveRange(
            existing.Where(row => !desired.Contains(row.Genre, StringComparer.OrdinalIgnoreCase)));

        var present = existing
            .Select(row => row.Genre)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var genre in desired.Where(g => !present.Contains(g)))
        {
            context.TrackGenres.Add(new TrackGenreEntity
            {
                SourceId = facet.SourceId,
                TrackId = facet.TrackId,
                Genre = genre
            });
        }
    }

    private static TrackIndexEntity ToEntity(TrackFacets facet, int rating)
    {
        return new TrackIndexEntity
        {
            SourceId = facet.SourceId,
            TrackId = facet.TrackId,
            Name = facet.Name,
            AlbumName = facet.AlbumName,
            ArtistName = facet.ArtistName,
            ArtistId = facet.ArtistId,
            DurationTicks = facet.Duration.Ticks,
            DateAddedUtc = facet.DateAddedUtc,
            TrackType = facet.TrackType,
            Rating = rating
        };
    }
}
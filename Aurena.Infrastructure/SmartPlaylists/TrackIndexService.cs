// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.SmartPlaylists;

// The write side of the facet read model. Suppliers push already-conformed TrackFacets here; this
// service owns the index tables and never reads back into a plugin context. Each upsert rebuilds the
// track's genre rows so the multi-valued genre stays in step with the pushed facts. A singleton over
// scoped contexts, like RatingService.
internal sealed class TrackIndexService(IServiceScopeFactory scopeFactory) : ITrackIndex
{
    public async Task UpsertAsync(IReadOnlyList<TrackFacets> facets, CancellationToken cancellationToken = default)
    {
        if (facets.Count == 0)
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();

        foreach (var facet in facets)
        {
            var existing = await context.TrackIndex
                .FindAsync([facet.SourceId, facet.TrackId], cancellationToken)
                .ConfigureAwait(false);

            if (existing is null)
            {
                context.TrackIndex.Add(ToEntity(facet));
            }
            else
            {
                existing.Name = facet.Name;
                existing.AlbumName = facet.AlbumName;
                existing.ArtistName = facet.ArtistName;
                existing.ArtistId = facet.ArtistId;
                existing.DurationTicks = facet.Duration.Ticks;
                existing.DateAddedUtc = facet.DateAddedUtc;
                existing.TrackType = facet.TrackType;
            }

            await RebuildGenresAsync(context, facet, cancellationToken).ConfigureAwait(false);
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
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();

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
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();
        return await context.TrackIndex
            .CountAsync(x => x.SourceId == sourceId, cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task RebuildGenresAsync(
        AurenaContext context, TrackFacets facet, CancellationToken cancellationToken)
    {
        var existing = await context.TrackGenres
            .Where(g => g.SourceId == facet.SourceId && g.TrackId == facet.TrackId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        context.TrackGenres.RemoveRange(existing);

        foreach (var genre in facet.Genres
                     .Where(g => !string.IsNullOrWhiteSpace(g))
                     .Select(g => g.Trim())
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            context.TrackGenres.Add(new TrackGenreEntity
            {
                SourceId = facet.SourceId,
                TrackId = facet.TrackId,
                Genre = genre
            });
        }
    }

    private static TrackIndexEntity ToEntity(TrackFacets facet) => new()
    {
        SourceId = facet.SourceId,
        TrackId = facet.TrackId,
        Name = facet.Name,
        AlbumName = facet.AlbumName,
        ArtistName = facet.ArtistName,
        ArtistId = facet.ArtistId,
        DurationTicks = facet.Duration.Ticks,
        DateAddedUtc = facet.DateAddedUtc,
        TrackType = facet.TrackType
    };
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TrackIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.Data.TrackIndex;

// The read side of the kernel facet read model. Opens a kernel-owned scope, hands the caller AsNoTracking
// IQueryables over the facet rows, genres, play history and ratings — all in one AurenaContext so a rating
// filter/sort joins in a single SQL statement — and returns whatever the caller materializes before the
// scope closes. A singleton over scoped contexts, like the write services.
internal sealed class TrackFacetReader(IServiceScopeFactory scopeFactory) : ITrackFacetReader
{
    public async Task<T> ReadAsync<T>(
        Func<ITrackFacetSources, CancellationToken, Task<T>> query, CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();
        return await query(new Sources(context), cancellationToken);
    }

    private sealed class Sources(AurenaContext context) : ITrackFacetSources
    {
        public IQueryable<TrackFacetRow> Tracks => context.TrackFacets.AsNoTracking();

        public IQueryable<TrackGenreRow> Genres => context.TrackGenres.AsNoTracking();

        public IQueryable<TrackPlayHistoryRow> Plays => context.TrackPlayHistory.AsNoTracking();

        public IQueryable<TrackRating> Ratings => context.TrackRatings.AsNoTracking();
    }
}
// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TrackIndex;

namespace Playlists.Plugin.SmartPlaylists;

// The query sources the translator correlates against when building a predicate over a single facet row
// (genres, play history and ratings each live in their own kernel table, linked softly by
// SourceId + TrackId). Supplied by ITrackFacetReader as AsNoTracking IQueryables inside the kernel's read
// scope, so a Rating/PlayCount/Genre rule compiles to a correlated subquery in one SQL statement.
internal sealed record QuerySources(
    IQueryable<TrackGenreRow> Genres,
    IQueryable<TrackPlayHistoryRow> Plays,
    IQueryable<TrackRating> Ratings);
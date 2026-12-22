// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Integrations.Library;

// What an album list page reads from the database: the album's own columns, its artist's name and its track
// durations. Carries no track entities, so a page of albums stays one cheap query.
internal sealed record AlbumSummaryRow(
    AlbumId Id,
    string Name,
    string? ArtistName,
    ArtistId ArtistId,
    int TrackCount,
    List<TimeSpan> TrackDurations,
    uint Year,
    DateTime DateAdded,
    List<string> Genres,
    string? MbReleaseGroupId);

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Playlists.Plugin.SmartPlaylists;

// The read seam: turns a definition into matching tracks via a single database query against the
// track-facet read model. Returns each match's keys plus its denormalised display facts, so a smart
// playlist's rows render without re-resolving against the owning plugin — only FilePath is resolved later,
// at playback, through the ITrackSource pipeline.
internal interface ISmartPlaylistEngine
{
    // How many tracks the definition matches. Cheap (COUNT) — used by the editor's preview/test.
    Task<int> CountAsync(SmartPlaylistDefinition definition, CancellationToken cancellationToken = default);

    // The matching tracks in sort order, capped by the definition's MaxTracks and, regardless, by an
    // internal materialization ceiling so a broad definition can't return an unbounded set. CountAsync
    // reports the true match total.
    Task<IReadOnlyList<SmartTrackRow>> ExecuteAsync(
        SmartPlaylistDefinition definition, CancellationToken cancellationToken = default);

    // The first <paramref name="take" /> matches as display rows, for the editor preview.
    Task<IReadOnlyList<SmartPreviewRow>> PreviewAsync(
        SmartPlaylistDefinition definition, int take, CancellationToken cancellationToken = default);

    // The distinct genres present in the index, sorted — populates the editor's genre dropdown so the
    // user picks an existing genre rather than typing one.
    Task<IReadOnlyList<string>> GetGenresAsync(CancellationToken cancellationToken = default);
}

// A matching track in the form the playlist consumes: SourceId names the owning plugin and TrackId is its
// string id (TrackId.ToString()) — the keys the resolve pipeline uses for playback — plus the denormalised
// display facts so the row renders without re-resolving. The album track number is not in the facet model,
// so smart-playlist rows show a position-only number.
internal sealed record SmartTrackRow(
    SourceId SourceId,
    string TrackId,
    string Name,
    string ArtistName,
    string AlbumName,
    long DurationTicks);

internal sealed record SmartPreviewRow(string Name, string ArtistName, string AlbumName);
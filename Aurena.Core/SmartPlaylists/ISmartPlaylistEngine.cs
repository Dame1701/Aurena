// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.SmartPlaylists;

// The read seam: turns a definition into matching tracks via a single database query against the
// track-facet read model. Returns lightweight (SourceId, TrackId) keys — the same shape a manual
// PlaylistTrack holds — so results flow into the existing ITrackSource resolve pipeline for playback.
public interface ISmartPlaylistEngine
{
    // How many tracks the definition matches. Cheap (COUNT) — used by the editor's preview/test.
    Task<int> CountAsync(SmartPlaylistDefinition definition, CancellationToken cancellationToken = default);

    // The matching track keys in sort order, capped by the definition's MaxTracks.
    Task<IReadOnlyList<SmartTrackKey>> ExecuteAsync(
        SmartPlaylistDefinition definition, CancellationToken cancellationToken = default);

    // The first <paramref name="take" /> matches as display rows, for the editor preview.
    Task<IReadOnlyList<SmartPreviewRow>> PreviewAsync(
        SmartPlaylistDefinition definition, int take, CancellationToken cancellationToken = default);

    // The distinct genres present in the index, sorted — populates the editor's genre dropdown so the
    // user picks an existing genre rather than typing one.
    Task<IReadOnlyList<string>> GetGenresAsync(CancellationToken cancellationToken = default);
}

// A track identity in the form the resolve pipeline consumes: SourceId names the owning plugin,
// TrackId is its string id (TrackId.ToString()).
public sealed record SmartTrackKey(string SourceId, string TrackId);

public sealed record SmartPreviewRow(string Name, string ArtistName, string AlbumName);

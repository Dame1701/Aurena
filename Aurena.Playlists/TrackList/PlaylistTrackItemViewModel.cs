// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using ReactiveUI;

namespace Aurena.Playlists.TrackList;

public class PlaylistTrackItemViewModel(ITrack track, int position) : ReactiveObject
{
    public ITrack Track { get; } = track;

    // The leading number: playlist position with the album track number in brackets (e.g. "3 (7)"),
    // matching the editor's track list. Falls back to just the position when the album number is unknown.
    public string Number => Track.Index > 0 ? $"{position} ({Track.Index})" : position.ToString();

    // "Artist — Album" second line, collapsing gracefully when one or both are missing. Sourced from the
    // resolved track's IDescribedTrack capability (album tracks carry it; others leave it empty).
    public string Subtitle => string.Join(
        " — ",
        new[]
            {
                (Track as IDescribedTrack)?.ArtistName,
                (Track as IDescribedTrack)?.AlbumName
            }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
}

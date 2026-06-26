// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Aurena.UI.TrackList;
using ReactiveUI;

namespace Playlists.Plugin.TrackList;

public class PlaylistTrackItemViewModel(ITrack track, int position) : ReactiveObject, ITrackRowViewModel
{
    public ITrack Track { get; } = track;

    public TrackId TrackId => Track.Id;

    // True only for the row that is the currently-playing track while playback is active and this is the
    // playing playlist. Drives the breathing row-highlight animation in the view.
    public bool IsBreathing
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // The track's position within the playlist (1-based).
    public int Position { get; } = position;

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
// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Aurena.UI.TrackList;
using ReactiveUI;

namespace Playlists.Plugin.TrackList;

public class PlaylistTrackItemViewModel(
    ITrack track,
    int position,
    IReadOnlyList<TrackContextActionViewModel> contextActions)
    : ReactiveObject, ITrackRowViewModel
{
    public ITrack Track { get; } = track;

    // The track's position within the playlist (1-based).
    public int Position { get; } = position;

    // The row's context-menu entries (Play Next / Add to Queue / any contributed action). Empty ⇒ no menu
    // (the code-behind cancels opening). Populated with their icons by the shared TrackContextMenu.
    public IReadOnlyList<TrackContextActionViewModel> ContextActions { get; } = contextActions;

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

    // Rating and favourite are properties of the underlying song (keyed by the track's SourceId+Id in the
    // cross-cutting Core services), not of this playlist row. The list VM hydrates both and writes edits
    // back through those services, so a change here updates the song everywhere it appears.
    public int Rating
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsFavourite
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public TrackId TrackId => Track.Id;

    // True only for the row that is the currently-playing track while playback is active and this is the
    // playing playlist. Drives the breathing row-highlight animation in the view.
    public bool IsBreathing
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}
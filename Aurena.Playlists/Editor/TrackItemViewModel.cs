// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Aurena.Core.Abstractions;
using Aurena.Playlists.Models;
using ReactiveUI;

namespace Aurena.Playlists.Editor;

public class TrackItemViewModel : ReactiveObject
{
    public TrackItemViewModel(PlaylistTrack playlistTrack, Action<TrackItemViewModel> onDelete, bool isEditable = true)
    {
        PlaylistTrack = playlistTrack;
        IsEditable = isEditable;
        DeleteTrackCommand = ReactiveCommand.Create(() => onDelete(this));
    }

    // False for tracks of a smart playlist: membership and order come from the query, so the row hides
    // its delete button and can't be dragged or reordered.
    public bool IsEditable { get; }

    public string Name => PlaylistTrack.ResolvedTrack?.Name ?? PlaylistTrack.TrackId;

    // Album/artist for display, populated by the source when the track resolved. Empty for tracks whose
    // source doesn't carry them (or that aren't resolved yet).
    public string ArtistName => (PlaylistTrack.ResolvedTrack as IDescribedTrack)?.ArtistName ?? string.Empty;

    public string AlbumName => (PlaylistTrack.ResolvedTrack as IDescribedTrack)?.AlbumName ?? string.Empty;

    // "Artist — Album" for the row's second line, collapsing gracefully when one or both are missing.
    public string Subtitle => string.Join(
        " — ", new[] { ArtistName, AlbumName }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public TimeSpan Duration => PlaylistTrack.ResolvedTrack?.Duration ?? TimeSpan.Zero;

    // The track's position within the playlist (1-based).
    public int Position => PlaylistTrack.Index + 1;

    // The leading number: the playlist position, with the track's album track-number in brackets when the
    // track is resolved (e.g. "3 (7)" = third in the playlist, track 7 on its album).
    public string Number => PlaylistTrack.ResolvedTrack is { } track
        ? $"{Position} ({track.Index})"
        : Position.ToString();

    public PlaylistTrack PlaylistTrack { get; }

    public ICommand DeleteTrackCommand { get; }
}
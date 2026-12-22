// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.UI;
using Playlists.Plugin.Data.Models;
using ReactiveUI;

namespace Playlists.Plugin.Editor;

public class TrackItemViewModel : ViewModelBase
{
    // Ctor is internal (the class stays public for XAML data templating) so it can take the internal row
    // snapshot: the editor's rows are immutable values now, never the live PlaylistTrack entity.
    internal TrackItemViewModel(PlaylistTrackSnapshot row, Action<TrackItemViewModel> onDelete, bool isEditable = true)
    {
        Row = row;
        IsEditable = isEditable;
        DeleteTrackCommand = ReactiveCommand.Create(() => onDelete(this));
    }

    // False for tracks of a smart playlist: membership and order come from the query, so the row hides
    // its delete button and can't be dragged or reordered.
    public bool IsEditable { get; }

    // Display reads straight from the row's denormalised columns — no resolution needed. Name falls back
    // to the raw id only if the columns were never populated.
    public string Name => string.IsNullOrEmpty(Row.Name) ? Row.TrackId : Row.Name;

    public string ArtistName => Row.ArtistName;

    public string AlbumName => Row.AlbumName;

    // "Artist — Album" for the row's second line, collapsing gracefully when one or both are missing.
    public string Subtitle => string.Join(
        " — ", new[]
        {
            ArtistName,
            AlbumName
        }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public TimeSpan Duration => TimeSpan.FromTicks(Row.DurationTicks);

    // The track's position within the playlist (1-based).
    public int Position => Row.Index + 1;

    internal PlaylistTrackSnapshot Row { get; }

    public ICommand DeleteTrackCommand { get; }
}
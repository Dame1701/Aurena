// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;

namespace Album.Plugin.Tracks;

// Owns reordering of the editable track list: move up/down, resort by disc + index, renumber per
// disc, and the move-enabled flags. Pure collection mutation — the view model drives the UI rebuild
// and dirty-state after calling these. effectiveDiscNumber resolves a track's disc accounting for
// in-progress edits (the view model knows whether edit mode is active).
internal sealed class TrackReorderController(
    ObservableCollection<TrackViewModel> tracks,
    Func<TrackViewModel, int> effectiveDiscNumber)
{
    public bool MoveUp(TrackViewModel vm)
    {
        var index = tracks.IndexOf(vm);
        if (index <= 0)
        {
            return false;
        }

        tracks.Move(index, index - 1);
        UpdateMoveability();
        return true;
    }

    public bool MoveDown(TrackViewModel vm)
    {
        var index = tracks.IndexOf(vm);
        if (index < 0 || index >= tracks.Count - 1)
        {
            return false;
        }

        tracks.Move(index, index + 1);
        UpdateMoveability();
        return true;
    }

    public void UpdateMoveability()
    {
        for (var i = 0; i < tracks.Count; i++)
        {
            tracks[i].CanMoveUp = i > 0;
            tracks[i].CanMoveDown = i < tracks.Count - 1;
        }
    }

    public void Resort()
    {
        var sorted = tracks
            .OrderBy(effectiveDiscNumber)
            .ThenBy(vm => int.TryParse(vm.EditIndex, out var n) ? n : int.MaxValue)
            .ToList();

        for (var i = 0; i < sorted.Count; i++)
        {
            var currentIndex = tracks.IndexOf(sorted[i]);
            if (currentIndex != i)
            {
                tracks.Move(currentIndex, i);
            }
        }

        UpdateMoveability();
    }

    public void Renumber()
    {
        var multiDisc = TrackItemsBuilder.IsMultiDisc(tracks, effectiveDiscNumber);
        var currentDisc = -1;
        var discTrackNumber = 0;

        for (var i = 0; i < tracks.Count; i++)
        {
            var vm = tracks[i];

            if (multiDisc && vm.Track.DiscNumber != currentDisc)
            {
                currentDisc = vm.Track.DiscNumber;
                discTrackNumber = 0;
            }

            discTrackNumber++;
            vm.EditIndex = discTrackNumber.ToString();
            vm.CanMoveUp = i > 0;
            vm.CanMoveDown = i < tracks.Count - 1;
        }
    }
}

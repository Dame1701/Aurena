// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;

namespace Albums.Plugin.Tracks;

// Owns reordering of the editable track list: move up/down, drop one track beside another, resort by
// disc + index, and renumber per disc. Pure collection mutation — the view model drives the UI rebuild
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
        return true;
    }

    /// <summary>
    ///     Drops <paramref name="vm" /> immediately before or after <paramref name="target" />, and gives it
    ///     the target's disc — so dragging a row past a disc header moves it to that disc as well as to that
    ///     position. Either half can be the whole change: a drop at a disc boundary re-discs a track that is
    ///     already in the right place.
    /// </summary>
    /// <returns>True if the order or the disc changed.</returns>
    public bool MoveTo(TrackViewModel vm, TrackViewModel target, bool insertBefore)
    {
        if (ReferenceEquals(vm, target))
        {
            return false;
        }

        var from = tracks.IndexOf(vm);
        var targetIndex = tracks.IndexOf(target);
        if (from < 0 || targetIndex < 0)
        {
            return false;
        }

        var to = insertBefore ? targetIndex : targetIndex + 1;

        // Move lifts the track out before re-inserting it, so every position below it shifts up one.
        if (to > from)
        {
            to--;
        }

        var moved = to != from;
        if (moved)
        {
            tracks.Move(from, to);
        }

        var disc = effectiveDiscNumber(target);
        var discChanged = effectiveDiscNumber(vm) != disc;
        if (discChanged)
        {
            vm.EditDiscNumber = disc.ToString();
        }

        return moved || discChanged;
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
    }

    public void Renumber()
    {
        var multiDisc = TrackItemsBuilder.IsMultiDisc(tracks, effectiveDiscNumber);
        var currentDisc = -1;
        var discTrackNumber = 0;

        foreach (var vm in tracks)
        {
            // The edited disc, not the saved one — it is what the list is grouped by, so a track dragged
            // (or typed) onto another disc restarts the numbering where the user can see the break.
            var disc = effectiveDiscNumber(vm);
            if (multiDisc && disc != currentDisc)
            {
                currentDisc = disc;
                discTrackNumber = 0;
            }

            discTrackNumber++;
            vm.EditIndex = discTrackNumber.ToString();
        }
    }
}
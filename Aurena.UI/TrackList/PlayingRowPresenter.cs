// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Subjects;
using Aurena.Core;
using Aurena.Core.TypedIds;

namespace Aurena.UI.TrackList;

// The now-playing concern shared by every details track list (album, retro collection, playlist):
// which row breathes, and keeping that row scrolled into view as playback advances — all resolved by
// track identity, so it works regardless of how a list groups, filters or re-orders its rows relative
// to the playing snapshot. The manual ListBox selection is deliberately left independent: a track
// change clears it (the breathing glow, not the selection, marks the playing row).
//
// Each list owns one of these and feeds it its current item list plus the open collection's id; the
// list keeps building its own items (disc headers, file-group headers, or a flat list) untouched.
public sealed class PlayingRowPresenter(IAudioPlayService playService)
{
    private readonly Subject<int> _scrollToItemIndex = new();

    // The view subscribes to bring the emitted item index into view. Carries playback-driven scrolls
    // (which can't ride the selection binding, since a track change clears the selection) and any
    // explicit focus scroll the list requests.
    public IObservable<int> ScrollToItemIndex => _scrollToItemIndex;

    // Re-marks the single breathing row — the playing track, matched by identity — across `items`,
    // clearing every other row's glow. Breathing only while playback is active and `openCollectionId`
    // is the collection being played. Returns that row's index within `items` (counting header rows),
    // or -1 when the open collection isn't the one playing.
    public int RefreshGlow(IReadOnlyList<object> items, Guid? openCollectionId)
    {
        var playingId = PlayingRowId(openCollectionId);
        var isPlaying = playService.State == PlayerState.Playing;
        var playingIndex = -1;

        for (var i = 0; i < items.Count; i++)
        {
            if (items[i] is not ITrackRowViewModel row)
            {
                continue;
            }

            var isPlayingRow = playingId is { } id && row.Track.Id == id;
            row.IsBreathing = isPlayingRow && isPlaying;
            if (isPlayingRow)
            {
                playingIndex = i;
            }
        }

        return playingIndex;
    }

    // A track change (next/previous or auto-advance): re-mark the glow, and when the open collection is
    // the one playing, clear the manual selection (it must not follow playback) and scroll the new
    // playing row into view.
    public void FollowPlayback(IReadOnlyList<object> items, Guid? openCollectionId, Action clearSelection)
    {
        var playingIndex = RefreshGlow(items, openCollectionId);
        if (playingIndex < 0)
        {
            return;
        }

        clearSelection();
        _scrollToItemIndex.OnNext(playingIndex);
    }

    // Brings the playing row into view without touching the selection — used when (re-)opening a
    // collection (e.g. the transport's "back to playing") where no track-change event fires.
    public void ScrollToPlaying(IReadOnlyList<object> items, Guid? openCollectionId)
    {
        var playingIndex = RefreshGlow(items, openCollectionId);
        if (playingIndex >= 0)
        {
            _scrollToItemIndex.OnNext(playingIndex);
        }
    }

    // Brings an arbitrary item index into view — used to follow a focused row (e.g. a search
    // "go to track") that the list has just selected.
    public void ScrollTo(int itemIndex)
    {
        if (itemIndex >= 0)
        {
            _scrollToItemIndex.OnNext(itemIndex);
        }
    }

    // The currently-playing row's id when `openCollectionId` is the collection being played; otherwise
    // null. Read from the playing snapshot by index, then matched against rows by identity.
    private TrackId? PlayingRowId(Guid? openCollectionId)
        => openCollectionId is { } id
           && playService.PlayingTrackCollection is { } playing
           && playing.CollectionId == id
            ? playService.GetTrackFromIndex(playService.PlayingTrackIndex)?.Id
            : null;
}
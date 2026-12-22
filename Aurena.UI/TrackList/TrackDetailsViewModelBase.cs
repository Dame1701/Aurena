// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Avalonia.Threading;

namespace Aurena.UI.TrackList;

// The shape every details track list shares (album, retro collection, playlist): it shows one open
// collection's rows and keeps the now-playing row glowing and scrolled into view as playback advances,
// then steps back to its plugin's grid. Each list still owns how it builds, groups and edits its rows —
// this base owns only the PlayingRowPresenter plumbing that was otherwise copied verbatim into all three.
//
// A track change re-marks the glow (matched by identity) and clears the manual selection; a player-state
// change re-marks the glow. Both bus handlers are marshalled onto the UI thread and lifetime-tracked.
public abstract class TrackDetailsViewModelBase : ViewModelBase, IPluginDetailsViewModel
{
    protected TrackDetailsViewModelBase(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IDispatcher dispatcher)
        : base(dispatcher, messageBus)
    {
        MessageBus = messageBus;
        PlayingRow = new PlayingRowPresenter(audioPlayService);

        // A multi-selection is the user part-way through a task (picking tracks to export), so playback
        // advancing must not wipe it. Clearing a lone anchor row still happens: that is the case the glow
        // is replacing, and leaving it highlighted would compete with the playing row.
        SubscribeOnUi<TrackChangedEvent>(_ =>
            PlayingRow.FollowPlayback(
                PlayingRowItems, OpenCollectionId,
                () =>
                {
                    if (SelectedItems.Count <= 1)
                    {
                        ClearSelection();
                    }
                }));
        SubscribeOnUi<MediaPlayerStateChangedEvent>(_ =>
            PlayingRow.RefreshGlow(PlayingRowItems, OpenCollectionId));

        // Rating, favourite and loudness belong to the song, not to the row showing it: a change made
        // anywhere — another list, a Subsonic client, a background analysis — must reflect on every row
        // standing for that song. Matched by the track's own (SourceId, Id), the identity the shared
        // stores are keyed by, so a list whose rows span sources (a playlist) needs no special case.
        Subscribe<TrackRatingChangedEvent>(OnTrackRatingChanged);
        Subscribe<TrackFavouriteChangedEvent>(OnTrackFavouriteChanged);
        Subscribe<TrackLoudnessChangedEvent>(OnTrackLoudnessChanged);
        Subscribe<TrackLoudnessMeasuredEvent>(OnTrackLoudnessMeasured);
    }

    protected IMemoryMessageBus MessageBus { get; }

    protected PlayingRowPresenter PlayingRow { get; }

    // The view subscribes to scroll the playing (or focused) row into view; the presenter raises it.
    public IObservable<int> ScrollToItemIndex => PlayingRow.ScrollToItemIndex;

    /// <summary>
    ///     The rows the list has selected, owned by the bound <c>ListBox</c> — it adds and removes as the user
    ///     ctrl- and shift-clicks. Holds whatever the list's Items hold, header rows included, which is why
    ///     consumers read <see cref="SelectedTrackIds" /> rather than this.
    /// </summary>
    public ObservableCollection<object> SelectedItems { get; } = [];

    /// <summary>
    ///     The selected rows' track ids; empty when nothing is selected, which every consumer reads as "all of
    ///     them". Group headers cannot leak in: they do not implement <see cref="ITrackRowViewModel" />, so
    ///     this filter drops them without the base needing to know any list's header type.
    /// </summary>
    public IReadOnlyCollection<TrackId> SelectedTrackIds =>
        [.. SelectedItems.OfType<ITrackRowViewModel>().Select(row => row.Track.Id)];

    // The rows the presenter scans (header rows included); each list exposes its own concrete Items.
    protected abstract IReadOnlyList<object> PlayingRowItems { get; }

    // The open collection's id, or null when nothing is shown.
    protected abstract Guid? OpenCollectionId { get; }

    // The one source every row in this list comes from, or null when they span sources (a playlist).
    // Purely an off-thread early-out — an incoming change is matched per row by identity regardless — so
    // an unrelated plugin's library sweep costs a comparison here rather than a dispatcher post per track.
    protected virtual SourceId? RowSource => null;

    public abstract void ShowCollection(TrackCollection collection, TrackId? focusTrackId);

    // Clears the manual ListBox selection on a track change — the breathing glow, not the selection,
    // marks the playing row.
    protected abstract void ClearSelection();

    // Steps back from the details view to the plugin's grid (media-panels) view.
    protected void NavigateBackToMediaPanels()
        => MessageBus.PublishLatest(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));

    private void OnTrackRatingChanged(TrackRatingChangedEvent e)
        => ApplyToRowsFor<ITrackRowViewModel>(e.SourceId, e.TrackId, row =>
        {
            row.Rating = e.Rating;

            // Keep the hydrated model in step, so a rebuild of the rows from it shows the new value.
            if (row.Track is IRatableTrack track)
            {
                track.Rating = e.Rating;
            }
        });

    // The WhenAnyValue write-back each list wires on the row is a no-op here: the value already equals the
    // incoming one, so DistinctUntilChanged swallows it and nothing echoes back to the service.
    private void OnTrackFavouriteChanged(TrackFavouriteChangedEvent e)
        => ApplyToRowsFor<ITrackRowViewModel>(e.SourceId, e.TrackId, row => row.IsFavourite = e.IsFavourite);

    private void OnTrackLoudnessChanged(TrackLoudnessChangedEvent e)
        => ApplyToRowsFor<ILoudnessTrackRowViewModel>(e.SourceId, e.TrackId, row =>
        {
            row.Loudness = e.Loudness;
            if (row.Track is ILoudnessCapableTrack track)
            {
                track.Loudness = e.Loudness;
            }
        });

    // A running analysis has just measured this track. Light its badge now rather than at its group's
    // commit — a group is committed as a unit, so every row would otherwise stay dark until the whole
    // album (or multi-subsong module) finished. The stored value follows in OnTrackLoudnessChanged; the
    // glyph does not flicker between the two, since both light it.
    private void OnTrackLoudnessMeasured(TrackLoudnessMeasuredEvent e)
        => ApplyToRowsFor<ILoudnessTrackRowViewModel>(e.SourceId, e.TrackId, row => row.LoudnessMeasured = true);

    // The source early-out runs on the bus lane; the row walk itself is marshalled, since PlayingRowItems
    // is UI-owned state that the list rebuilds on the dispatcher.
    private void ApplyToRowsFor<TRow>(
        SourceId sourceId,
        TrackId trackId,
        Action<TRow> apply,
        [CallerMemberName] string operation = "")
        where TRow : ITrackRowViewModel
    {
        if (RowSource is { } source && source != sourceId)
        {
            return;
        }

        OnUi(
            () =>
            {
                foreach (var row in PlayingRowItems.OfType<TRow>())
                {
                    if (row.Track.SourceId == sourceId && row.Track.Id == trackId)
                    {
                        apply(row);
                    }
                }
            },
            operation);
    }
}

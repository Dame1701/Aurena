// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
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

        SubscribeOnUi<TrackChangedEvent>(_ =>
            PlayingRow.FollowPlayback(PlayingRowItems, OpenCollectionId, ClearSelection));
        SubscribeOnUi<MediaPlayerStateChangedEvent>(_ =>
            PlayingRow.RefreshGlow(PlayingRowItems, OpenCollectionId));
    }

    protected IMemoryMessageBus MessageBus { get; }

    protected PlayingRowPresenter PlayingRow { get; }

    // The view subscribes to scroll the playing (or focused) row into view; the presenter raises it.
    public IObservable<int> ScrollToItemIndex => PlayingRow.ScrollToItemIndex;

    // The rows the presenter scans (header rows included); each list exposes its own concrete Items.
    protected abstract IReadOnlyList<object> PlayingRowItems { get; }

    // The open collection's id, or null when nothing is shown.
    protected abstract Guid? OpenCollectionId { get; }

    // Clears the manual ListBox selection on a track change — the breathing glow, not the selection,
    // marks the playing row.
    protected abstract void ClearSelection();

    public abstract void ShowCollection(TrackCollection collection, TrackId? focusTrackId);

    // Steps back from the details view to the plugin's grid (media-panels) view.
    protected void NavigateBackToMediaPanels()
        => MessageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));
}

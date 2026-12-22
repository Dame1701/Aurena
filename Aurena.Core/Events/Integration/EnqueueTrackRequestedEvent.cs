// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.Playback;

namespace Aurena.Core.Events;

/// <summary>
///     Requests a track be added to the "Up Next" play queue — the "Play Next" (<see cref="QueuePosition.Next" />)
///     and "Add to Queue" (<see cref="QueuePosition.End" />) gestures. A command: it is published from arbitrary
///     caller threads (a track-list context menu, the remote API, the assistant) and applied on the audio
///     service's serial lane, which owns the queue state — so the publishers never touch that state directly
///     (AURBUS002). The outcome surfaces later as the ordinary track-change / queue-state notifications.
///     <para>
///         Carries an immutable <see cref="TrackCollectionSnapshot" /> (never a live aggregate, so it clears
///         <c>AUREVT001</c>) together with the track's <see cref="Index" /> into it — the exact position the
///         queue plays and, on drain, the collection it switches to gaplessly via the advance seam.
///     </para>
/// </summary>
public sealed record EnqueueTrackRequestedEvent(
    TrackCollectionSnapshot Collection,
    int Index,
    QueuePosition Position) : AppEvent, IIntegrationEvent, IAppCommand;
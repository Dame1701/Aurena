// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     One track has just been measured by the deep-loudness pass — a <b>display-only</b> signal, carrying no
///     value and changing nothing in the store. It exists because a group is committed as a unit: an album's
///     gain is a function of every track, so nothing is written (and no
///     <see cref="TrackLoudnessChangedEvent" /> fires) until the whole album is measured, leaving the rows on
///     screen unlit through a long run. This lights each row as its own measurement lands, and the real value —
///     with its figures and provenance — replaces it moments later when the group commits.
///     <para>
///         Deliberately not persisted and deliberately valueless: writing a provisional row would mark it
///         <c>DeepAnalysis</c> in the store, and a cancel or crash mid-group would then leave rows a resume
///         treats as already done. Because this only ever touches the UI, the worst a lost run costs is some
///         rows that looked lit and are unlit again on reload.
///     </para>
///     <para>
///         Integration: published by the engine's loudness measurer, consumed by each plugin's track list.
///         Emitted only for a track that actually measured — one that failed to decode stays unlit.
///     </para>
/// </summary>
public sealed record TrackLoudnessMeasuredEvent(SourceId SourceId, TrackId TrackId) : AppEvent, IIntegrationEvent;
// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     One group of tracks (an album, or a retro module) the deep-loudness pass has just measured, carrying
///     only what the Scan tab needs to show it as an "Analysed" found-list row. Published by the generic
///     loudness measurer once a group is committed; the host's Scan tab routes it to the tab for
///     <see cref="PoolId" />, exactly as it routes a scanner's <see cref="MediaScanItemFoundEvent" />.
///     <para>
///         <see cref="TrackCount" /> is how many tracks in the group actually measured (a group can commit with
///         some of its tracks failed), so the Scan tab can tally analysed *tracks* alongside the group rows.
///     </para>
///     <para>
///         Integration (a concrete cross-assembly subscriber in the host) and deliberately display-only: the
///         engine names no domain concept — the plugin that produced the group filled these generic
///         id/label fields, and the engine carries them opaquely. Emitted only for a group that actually
///         measured at least one track (a fully-skipped group produces no row).
///     </para>
/// </summary>
public sealed record LoudnessGroupAnalysedEvent(
    MediaPoolId PoolId,
    string Source,
    string Name,
    string Subtitle,
    string RelativePath,
    int TrackCount) : AppEvent, IIntegrationEvent;
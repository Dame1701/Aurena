// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     One group of tracks (an album, or a retro module) the deep-loudness pass could not measure at all —
///     nothing in it produced a usable measurement (a tune with no known length, audio that would not decode,
///     a synthesiser that stalled). Carries what the Scan tab needs to show it as a red "Failed" found-list
///     row, with <see cref="Reason" /> a short human explanation. The mirror of
///     <see cref="LoudnessGroupAnalysedEvent" />: published by the generic loudness measurer once a fully-failed
///     group is committed, routed by the host's Scan tab to the tab for <see cref="PoolId" />.
///     <para>
///         Integration (a concrete cross-assembly subscriber in the host) and deliberately display-only: the
///         engine names no domain concept — the plugin that produced the group filled the generic id/label
///         fields, the engine carries them opaquely and supplies only the failure reason.
///     </para>
/// </summary>
public sealed record LoudnessGroupFailedEvent(
    MediaPoolId PoolId,
    string Source,
    string Name,
    string Reason,
    string RelativePath) : AppEvent, IIntegrationEvent;
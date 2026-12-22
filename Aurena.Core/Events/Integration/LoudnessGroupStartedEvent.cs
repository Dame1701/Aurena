// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     The deep-loudness pass has begun measuring a group (an album, or a retro module) belonging to
///     <see cref="PoolId" />. The deep-analysis analogue of the file walk's per-pool "started" signal: the
///     host's Scan tab breathes that pool's tab for the duration, so the pulse follows where analysis is
///     happening now rather than lagging to where a group just finished. Published by the generic loudness
///     measurer as each group's measurement begins (only for a group the producing plugin labelled, so a
///     pool is known).
///     <para>
///         Integration (a concrete cross-assembly subscriber in the host) and deliberately minimal — it names
///         no domain concept, carrying only the pool id the engine already holds on the group's label.
///     </para>
/// </summary>
public sealed record LoudnessGroupStartedEvent(MediaPoolId PoolId) : AppEvent, IIntegrationEvent;
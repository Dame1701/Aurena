// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     A collection-scoped deep-loudness run has finished — the workflow a context menu's "Analyse loudness"
///     submits, for the one album or retro collection the user picked. Published by the engine's scope-scoped
///     loudness node when it completes, so the plugin that asked can acknowledge it on screen (both surfaces
///     flash the artwork, as a completed rescan does). A cancelled or faulted run never gets here.
///     <para>
///         Published even when the run measured nothing (an already-analysed collection on an unforced request,
///         or one deleted between submit and run): the flash acknowledges that the action the user invoked has
///         finished, which is exactly the confirmation they otherwise never get when nothing changed.
///     </para>
///     <para>
///         Integration (concrete cross-assembly subscribers in the album and retro plugins) and deliberately
///         opaque: <see cref="SourceId" /> says whose collection it is and <see cref="ScopeKey" /> is that
///         plugin's own handle for it — the same pair the node was given. The engine names no domain concept;
///         each subscriber recognises its own source and interprets the key itself.
///     </para>
/// </summary>
public sealed record ScopedLoudnessAnalysisCompletedEvent(SourceId SourceId, string ScopeKey)
    : AppEvent, IIntegrationEvent;
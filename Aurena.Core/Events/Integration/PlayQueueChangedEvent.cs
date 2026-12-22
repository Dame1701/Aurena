// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Playback;

namespace Aurena.Core.Events;

/// <summary>
///     Announces the current contents of the "Up Next" play queue, head first, whenever it changes (enqueue,
///     drain, remove, clear). A notification the queue owner publishes on its lane; the transport's "Up Next"
///     panel (another assembly) rebuilds its list from it. Carries an <see cref="ImmutableArray{T}" /> of
///     immutable <see cref="PlayQueueEntrySnapshot" />, so it never puts live queue state on the bus.
/// </summary>
public sealed record PlayQueueChangedEvent(ImmutableArray<PlayQueueEntrySnapshot> Entries)
    : AppEvent, IIntegrationEvent;
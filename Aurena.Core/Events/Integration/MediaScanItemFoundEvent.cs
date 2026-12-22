// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     A single <em>file</em> a scan added or found genuine changes in — one row in the hub's found
///     list, named by <see cref="Name" /> over the <see cref="Subtitle" /> of the album / retro
///     collection holding it. The central scan hub routes it to the tab for <see cref="PoolId" /> and
///     tags the row with its <see cref="Source" /> and <see cref="Status" />, so a future scanning
///     plugin appears in the hub simply by publishing this event.
///     <para>
///         <see cref="RelativePath" /> is pool-relative and points at the file itself, so the directory
///         holding it identifies the group the row belongs to — that is what the hub's per-source
///         tally counts (see <c>PoolSourceCount</c>), which is why a publisher must not report a
///         group-level row against a path it shares with its files.
///     </para>
/// </summary>
public sealed record MediaScanItemFoundEvent(
    MediaLibraryId Source,
    MediaPoolId PoolId,
    string Name,
    string Subtitle,
    string RelativePath,
    MediaScanItemStatus Status) : AppEvent, IIntegrationEvent;
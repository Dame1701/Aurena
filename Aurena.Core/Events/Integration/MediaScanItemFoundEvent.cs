// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     A single item (album, retro collection, …) a scan added or found genuine changes in. The
///     central scan hub routes it to the tab for <see cref="PoolId" /> and tags the row with its
///     <see cref="Source" /> and <see cref="Status" />, so a future scanning plugin appears in the
///     hub simply by publishing this event.
/// </summary>
public sealed record MediaScanItemFoundEvent(
    MediaLibraryId Source,
    MediaPoolId PoolId,
    string Name,
    string Subtitle,
    string RelativePath,
    MediaScanItemStatus Status) : AppEvent, IIntegrationEvent;

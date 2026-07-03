// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace Aurena.Audio.Events;

/// <summary>
///     Published by <c>AudioPlayService</c> to itself whenever the next-track preroll must be
///     recomputed from outside a bus handler — the public <c>UpdateNextTrack()</c> and the
///     <c>TrackPlayMode</c> setter. Routing these through the bus (rather than a fire-and-forget
///     <c>_ = PreloadNextAsync()</c>) puts the preload on the service's own serial lane, so it can
///     never run concurrently with the handlers that also mutate the pending-next-track state.
///     See <c>docs/message-bus.md</c> ("dispatch vs fire-and-forget").
/// </summary>
internal sealed record PreloadNextRequestedEvent : AppEvent, IDomainEvent;

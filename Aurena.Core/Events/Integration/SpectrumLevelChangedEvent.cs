// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Events;

/// <summary>
///     Posted approximately every 60 ms while audio is playing.
///     <see cref="Levels" /> contains 10 normalised magnitudes (0 = silence, 1 = full scale)
///     corresponding to the same 10 frequency bands as the equaliser.
/// </summary>
public sealed record SpectrumLevelChangedEvent(float[] Levels) : AppEvent, IIntegrationEvent;
// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;

namespace Aurena.Core.Events;

/// <summary>
///     Posted approximately every 60 ms while audio is playing.
///     <see cref="Levels" /> contains 10 normalised magnitudes (0 = silence, 1 = full scale)
///     corresponding to the same 10 frequency bands as the equaliser.
/// </summary>
public sealed record SpectrumLevelChangedEvent(ImmutableArray<float> Levels) : AppEvent, IIntegrationEvent;
// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;

namespace Aurena.Core.Events;

/// <summary>
///     Posted every 33 ms of audio (~30 Hz) while something is playing, by the pad probe that reads the
///     PCM chain.
///     <see cref="Levels" /> contains 10 normalised magnitudes (0 = silence, 1 = full scale)
///     corresponding to the same 10 frequency bands as the equaliser.
/// </summary>
public sealed record SpectrumLevelChangedEvent(ImmutableArray<float> Levels) : AppEvent, IIntegrationEvent;
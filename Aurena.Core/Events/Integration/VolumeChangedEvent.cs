// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     The output level changed.
///     <para>
///         <paramref name="Source" /> says whose level it is. Ordinarily Aurena's own, which is the one
///         worth remembering between runs; under bit-perfect output the fader moves the <i>device's</i>
///         instead, and that level belongs to the machine — persisting it would overwrite the user's own
///         setting with a number that was never theirs.
///     </para>
/// </summary>
public sealed record VolumeChangedEvent(
    float Volume, bool IsMuted, AudioVolumeSource Source = AudioVolumeSource.App) : AppEvent, IIntegrationEvent;
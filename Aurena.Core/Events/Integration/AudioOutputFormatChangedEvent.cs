// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     What the pipeline is doing and what the hardware is doing with it, published after it has
///     reconfigured rather than when a rate is asked for.
///     <para>
///         <paramref name="BusFormat" /> is what Aurena is processing — the playing file's own rate — and
///         <paramref name="OutputFormat" /> is what leaves for the device. They differ whenever a rate is
///         pinned, which is exactly when a track change moves one and not the other.
///     </para>
///     <para>
///         <paramref name="EqualiserOversampled" /> reports whether the equaliser is currently running at
///         double rate. Nobody chooses that any more — the pipeline turns it on when the curve and the bus
///         rate between them make it worth doing — so the only way to show it is to be told.
///     </para>
///     <para>
///         <paramref name="BitPerfect" /> is how much of bit-perfect output is being achieved, as opposed
///         to how much was asked for — see <see cref="BitPerfectState" />. It rides with the formats
///         because it is an answer about the same journey, and because the stage that can tell (the
///         coordinator, which asked the hardware and was answered) is the one publishing this.
///     </para>
///     <para>
///         <paramref name="DeviceSampleRate" /> is the rate the audio device itself is running at, or 0 when
///         the platform cannot say. It is carried here because the two facts are only meaningful together:
///         the OS converts whatever it is sent to the device's rate, so a pipeline running at 96 kHz into a
///         48 kHz device is being resampled by the OS on the way out, and a readout showing only the first
///         number would say the opposite of what is happening.
///     </para>
///     <para>
///         <paramref name="VolumeSource" /> is whose volume the fader is moving now. It rides here because
///         it changes for the same reason and at the same moment everything else in this event does: the
///         mode engaging is what takes Aurena's own volume out of the chain and puts the device's in reach.
///     </para>
/// </summary>
public sealed record AudioOutputFormatChangedEvent(
    PcmFormat OutputFormat,
    PcmFormat BusFormat,
    int DeviceSampleRate,
    bool EqualiserOversampled,
    BitPerfectState BitPerfect = BitPerfectState.Off,
    AudioVolumeSource VolumeSource = AudioVolumeSource.App,
    int DeviceSampleWidth = 0) : AppEvent, IIntegrationEvent;

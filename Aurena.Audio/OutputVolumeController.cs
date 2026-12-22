// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Services;

namespace Aurena.Audio;

/// <summary>
///     Whose volume the fader moves, and the one place that decides.
///     <para>
///         Ordinarily it is Aurena's own: a multiply applied to the samples on their way through the
///         pipeline. Bit-perfect output takes that away — the mode's promise is that nothing alters a
///         sample, so the volume element leaves the chain — and where the mode also holds the device, the
///         system's own slider is locked out too. Between them they leave no way to change the level
///         without leaving the mode.
///     </para>
///     <para>
///         So in that mode the fader moves the <i>device's</i> volume instead, which is not ours to be
///         accused of altering: on a DAC whose control is a hardware attenuator the samples arrive exactly
///         as sent and are turned down after conversion. A device with no control of its own leaves the
///         fader with nothing to move, and it says so rather than pretending.
///     </para>
///     <para>
///         This sits between <see cref="AudioPlayService" /> and the two places a level can live so that
///         every caller — the transport, the remote API, the assistant — is routed by asking for the volume
///         rather than by each knowing the rule.
///     </para>
/// </summary>
internal sealed class OutputVolumeController(
    IMediaPlayerEngine engine, IOutputDeviceVolume deviceVolume, AudioOutputSettings settings)
{
    /// <summary>
    ///     Which volume a read or a write lands on right now.
    ///     <para>
    ///         Decided from the mode as <i>requested</i> rather than as achieved, because that is what the
    ///         chain is built from: the volume element is left out the moment bit-perfect is asked for,
    ///         whether or not the device went on to grant sole use. A fader routed on the achieved state
    ///         would move an element that is not in the chain.
    ///     </para>
    /// </summary>
    public AudioVolumeSource Source => ResolveSource(settings.IsBitPerfect, deviceVolume.HasVolumeControl);

    /// <summary>
    ///     The rule itself, as a function of the two facts it turns on, so the coordinator can announce the
    ///     same answer this routes on without the decision being written twice.
    /// </summary>
    public static AudioVolumeSource ResolveSource(bool isBitPerfect, bool deviceHasVolumeControl)
        => !isBitPerfect ? AudioVolumeSource.App
            : deviceHasVolumeControl ? AudioVolumeSource.Device
            : AudioVolumeSource.None;

    /// <summary>
    ///     The level on a 0..1 scale. Reading in <see cref="AudioVolumeSource.Device" /> asks the hardware,
    ///     so the fader shows where the device actually is when the mode engages rather than carrying
    ///     Aurena's own level onto it.
    /// </summary>
    public float Volume
    {
        get => Source switch
        {
            // A device that will not answer falls back to Aurena's level rather than to zero: a fader that
            // slams to silence because a read failed is worse than one showing a number that is stale.
            AudioVolumeSource.Device => deviceVolume.CurrentVolume() ?? engine.Volume,
            _ => engine.Volume
        };
        set
        {
            if (Source is AudioVolumeSource.Device && deviceVolume.TrySetVolume(value))
            {
                return;
            }

            // Everything else — the ordinary mode, no device control, or a write the device refused —
            // lands on Aurena's own. In bit-perfect that element is not in the chain, so it changes nothing
            // audible; what it does do is keep the level the user chose, ready for the mode being switched
            // off. Losing it would mean coming back to a fader that had moved on its own.
            engine.Volume = value;
        }
    }

    /// <summary>
    ///     Mute, routed the same way. The device's own mute is used where it has one, because it is what
    ///     the user's other applications and the menu bar will agree with.
    /// </summary>
    public bool IsMuted
    {
        get => Source switch
        {
            AudioVolumeSource.Device => deviceVolume.CurrentMute() ?? engine.IsMuted,
            _ => engine.IsMuted
        };
        set
        {
            if (Source is AudioVolumeSource.Device && deviceVolume.TrySetMute(value))
            {
                return;
            }

            engine.IsMuted = value;
        }
    }
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core;

/// <summary>Whose volume the fader is actually moving.</summary>
public enum AudioVolumeSource
{
    /// <summary>Aurena's own, applied to the samples on their way through the pipeline. The ordinary case.</summary>
    App,

    /// <summary>
    ///     The device's own control, written straight to the hardware. Used while bit-perfect output is on,
    ///     where Aurena may not touch the samples but the device may still attenuate what it converts.
    /// </summary>
    Device,

    /// <summary>
    ///     Nobody's — bit-perfect output is on and the device offers no control of its own, so there is
    ///     nothing for the fader to move. A fixed-line-out DAC is the usual reason, and the answer there is
    ///     its own knob or the preamp after it.
    /// </summary>
    None
}

/// <summary>
///     The output device's own volume control, where it has one.
///     <para>
///         This exists because bit-perfect output takes the fader away twice over. Aurena's own volume is a
///         multiply, so the mode switches it out of the chain; and where the mode also holds the device
///         (macOS hog mode), the system's volume is locked out too — leaving no way to change the level
///         without leaving the mode, setting it, and coming back.
///     </para>
///     <para>
///         The device's own control is the way out, because it is not ours: the process holding the device
///         may still write it, and on a DAC whose volume is a hardware attenuator the samples we sent
///         arrive exactly as sent and are turned down after conversion. <b>Whether that is true is the
///         device's business, and no platform will say.</b> A device implementing its volume in software
///         does so out of our sight, so this is offered as the <i>device's</i> volume rather than as a
///         promise about the bits — which is also why it is only reached through a mode the user turned on
///         deliberately.
///     </para>
///     <para>
///         Everything here is best-effort: a device with no control, one that has gone away, or a platform
///         with no implementation answers false or null, and the caller leaves the fader alone.
///     </para>
/// </summary>
public interface IOutputDeviceVolume
{
    /// <summary>
    ///     Whether the current default output device has a volume this process may write. False is the
    ///     ordinary answer for a fixed-output DAC, and for every platform whose query is not written.
    /// </summary>
    bool HasVolumeControl { get; }

    /// <summary>The device's level as 0..1, or null when it cannot be read.</summary>
    float? CurrentVolume();

    /// <summary>
    ///     Move the device to <paramref name="level" /> (0..1), returning whether it now is there. The
    ///     first successful write remembers what the device was on, for <see cref="RestoreOriginalVolume" />.
    /// </summary>
    bool TrySetVolume(float level);

    /// <summary>Whether the device is muted, or null when it has no mute control or cannot be read.</summary>
    bool? CurrentMute();

    /// <summary>Mute or unmute the device, returning whether it now is as asked.</summary>
    bool TrySetMute(bool muted);

    /// <summary>
    ///     Put the device back to the level it was on before Aurena first moved it, and forget it. Called
    ///     when bit-perfect output is switched off, when the device changes, and on the way out — the same
    ///     lifetime as <see cref="IOutputDeviceRate.RestoreOriginalRate" />, and best-effort for the same
    ///     reason: the state is the machine's, and a process that dies leaves the level where it was.
    /// </summary>
    void RestoreOriginalVolume();

    /// <summary>
    ///     What the device was on before Aurena first moved it, or null when it has not moved one.
    ///     <para>
    ///         Read so the level can be persisted: the device's level is machine-wide state with no owner,
    ///         and a process that dies leaves it where Aurena put it. Remembering it outside the process is
    ///         what lets the next run put it back.
    ///     </para>
    /// </summary>
    float? VolumeBeforeAurena { get; }

    /// <summary>
    ///     Adopt a level remembered from a previous run as the one to restore, if this run has not already
    ///     read one for itself. Lets a session that ended without restoring be put right by the next.
    /// </summary>
    void AdoptVolumeBeforeAurena(float level);

    /// <summary>
    ///     Raised when the device's level changed without us — its own knob, or the buttons on a keyboard
    ///     while the device is not held. Arrives on the platform's notification thread, so a handler
    ///     publishes rather than mutates. Never raised by an implementation that cannot be notified.
    /// </summary>
    event Action? VolumeChanged;
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core;

/// <summary>How a platform puts its audio hardware on a chosen rate — if it lets an application at all.</summary>
public enum AudioDeviceRateControl
{
    /// <summary>It does not, or Aurena cannot yet ask. Whatever is sent is converted by the OS.</summary>
    None,

    /// <summary>
    ///     The device's rate is a shared property an application may write, and the OS moves everyone else
    ///     along with it. macOS works this way, which is why bit-perfect playback there costs nothing but
    ///     the setting.
    /// </summary>
    SetsRateDirectly,

    /// <summary>
    ///     The rate can only be chosen by taking the device exclusively, bypassing the system mixer.
    ///     Windows' shared mix format is the user's setting and no API changes it; PulseAudio fixes its
    ///     sink rate at start-up. Both leave exclusive access as the only route, which is a real trade:
    ///     nothing else on the machine can play audio while Aurena holds the device.
    /// </summary>
    RequiresExclusiveOutput
}

/// <summary>
///     What rate the audio device itself is running at — the last stage of the chain, and the one Aurena
///     does not own. Whatever the pipeline sends is converted to this by the OS before it reaches the
///     hardware, so without it a readout claiming "96 kHz" is only describing the part of the journey
///     Aurena can see.
///     <para>
///         Implementations query the platform's audio stack directly. GStreamer cannot answer this: its
///         sink accepts any rate and lets the OS convert, and on macOS the audio plugin exposes no device
///         provider at all.
///     </para>
/// </summary>
public interface IOutputDeviceRate
{
    /// <summary>
    ///     The default output device's current rate in Hz, or 0 when it cannot be determined — an
    ///     unsupported platform, or a device that has gone away. A caller treats 0 as "don't know" and says
    ///     nothing about the device rather than guessing at one.
    /// </summary>
    int CurrentSampleRate();

    /// <summary>
    ///     Which device that rate belongs to — an opaque token that changes when the platform's default
    ///     output device changes, or null when this platform cannot say.
    ///     <para>
    ///         Only ever compared against the last one read, never parsed or shown: what it means differs
    ///         per platform (a CoreAudio object id, a WASAPI endpoint id, a PulseAudio sink name) and none
    ///         of them is a name a user would recognise.
    ///     </para>
    ///     <para>
    ///         It matters because an audio sink binds to whichever device it resolved when it opened and
    ///         never re-resolves. Plug a monitor back in and the system default moves, but the sink carries
    ///         on feeding the device it started with — which is why the audio stays on the laptop speakers
    ///         until the app is restarted. Noticing this token changed is what tells the output chain to
    ///         re-open. Null is "no information", never a change: a platform that cannot answer behaves
    ///         exactly as it did before.
    ///     </para>
    /// </summary>
    string? CurrentDeviceId();

    /// <summary>
    ///     How this platform lets an application choose the hardware's rate, which decides what asking for
    ///     one actually costs — a property write, or exclusive use of the device.
    /// </summary>
    AudioDeviceRateControl RateControl { get; }

    /// <summary>
    ///     Raised when the device's rate, or which device is the default, has changed underneath us —
    ///     someone moving the rate in Audio MIDI Setup, or plugging in a DAC.
    ///     <para>
    ///         Arrives on whatever thread the platform notifies on, so a handler must treat it as an entry
    ///         point from outside: publish, don't mutate. An implementation that cannot be notified never
    ///         raises it, and its callers fall back to re-reading at the moments they already do.
    ///     </para>
    /// </summary>
    event Action? Changed;

    /// <summary>
    ///     Every rate the device can actually be run at, ascending, or empty when there is no such list to
    ///     offer — the platform cannot enumerate them, or cannot move the device at all.
    ///     <para>
    ///         This is a shorter list than the one Aurena offers as a resample target, and deliberately so:
    ///         any rate can be resampled to, including the deliberately lo-fi, but a rate the hardware does
    ///         not have is one it will simply refuse.
    ///     </para>
    ///     <para>
    ///         Empty therefore also answers "can this platform drive the device at all" — a non-empty list
    ///         is exactly the set <see cref="TrySetSampleRate" /> could accept, so a caller needs no second
    ///         capability flag to know whether to offer the choice.
    ///     </para>
    /// </summary>
    IReadOnlyList<int> SupportedSampleRates();

    /// <summary>
    ///     Ask the device to run at <paramref name="sampleRate" />, returning whether it now does.
    ///     <para>
    ///         This is the only thing in Aurena that changes state outside it: the device's rate belongs to
    ///         the whole machine, every other application is moved with it, and nothing restores it if the
    ///         process dies. It exists because it is the one way a 96 kHz file reaches the hardware at
    ///         96 kHz — every other arrangement converts somewhere — so it is opt-in, and false (refused,
    ///         unsupported, or no platform implementation) leaves everything exactly as it was.
    ///     </para>
    /// </summary>
    bool TrySetSampleRate(int sampleRate);

    /// <summary>
    ///     How many bits of each sample the device is actually carrying, or 0 when it cannot be determined.
    ///     <para>
    ///         The rate's other half, and just as capable of quietly undoing the chain's work: a device
    ///         configured to carry sixteen bits narrows every sample of a 24-bit file on its way to the
    ///         converter, and does it after the last stage Aurena can see. A caller treats 0 as "don't
    ///         know" and claims nothing about the width — which is what every platform whose query is not
    ///         written answers.
    ///     </para>
    /// </summary>
    int CurrentSampleWidth();

    /// <summary>
    ///     Ask the device to carry at least <paramref name="significantBits" /> bits per sample, returning
    ///     whether it now carries that many or more.
    ///     <para>
    ///         Only bit-perfect output asks. Like the rate, this is machine-wide state with no owner, and
    ///         the mode that converts anyway gains nothing by reconfiguring the hardware — so a mode that
    ///         is not promising to leave samples alone has no business here.
    ///     </para>
    ///     <para>
    ///         Wider than asked for is success, not a miss: a 24-bit file in a 32-bit container arrives
    ///         with every bit intact. Narrower is the failure this exists to detect, and false is how a
    ///         caller learns not to call the result bit-perfect. <see cref="RestoreOriginalRate" /> puts
    ///         back whatever this changed.
    ///     </para>
    /// </summary>
    bool TrySetSampleWidth(int significantBits);

    /// <summary>
    ///     Ask for sole use of the device, so that nothing else on the machine can mix into what reaches
    ///     the hardware. Returns whether Aurena now holds it.
    ///     <para>
    ///         Only bit-perfect output asks, and only where the rate is a property write
    ///         (<see cref="AudioDeviceRateControl.SetsRateDirectly" />) — that is the case where a rate can
    ///         be reached without sole use, so sole use is a separate thing to ask for. Where a rate can
    ///         only be reached by taking the device
    ///         (<see cref="AudioDeviceRateControl.RequiresExclusiveOutput" />) the sink does it by opening
    ///         the device that way, and this returns false because it is not the route.
    ///     </para>
    ///     <para>
    ///         Refusal is ordinary rather than exceptional: something else may hold the device already. A
    ///         caller that is refused still plays — it simply cannot claim that nothing else altered what
    ///         was heard.
    ///     </para>
    /// </summary>
    bool TryTakeExclusiveUse();

    /// <summary>
    ///     Give sole use back, if this process took it. Best-effort and idempotent, and a no-op for an
    ///     implementation that never takes it.
    /// </summary>
    void ReleaseExclusiveUse();

    /// <summary>
    ///     Put the device back to the rate <i>and width</i> it was on before Aurena first moved it, if it
    ///     did. A no-op for an implementation that never moves anything, and best-effort by nature: the
    ///     state is machine-wide and nothing guarantees this runs, so a process that dies leaves the device
    ///     where it was.
    ///     <para>
    ///         Both together rather than a restore each, because they are taken together: the width is only
    ///         ever changed by the mode that changed the rate, at the moment it changed it, so a caller
    ///         that put one back and not the other would be leaving the machine half-borrowed.
    ///     </para>
    /// </summary>
    void RestoreOriginalRate();
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Audio.Pcm;

// The slice of GStreamerPcmBridge that AudioOutputCoordinator drives — the output end of the chain, as
// opposed to the playback end IPcmBridge covers. Extracted for the same reason: the policy deciding what
// rate to pin, and whether to move the hardware to it, is worth testing without a live GStreamer pipeline,
// and that policy is the one part of Aurena that reaches outside the application.
internal interface IPcmOutputControl
{
    /// <summary>What the device is being fed — the pinned rate if there is one, else the bus's own.</summary>
    PcmFormat OutputFormat { get; }

    /// <summary>
    ///     What the pipeline is processing, which is the playing file's own rate. Distinct from
    ///     <see cref="OutputFormat" /> whenever a rate is pinned: the mix, the equaliser and the meter all
    ///     work here, and only what leaves for the device is converted.
    /// </summary>
    PcmFormat BusFormat { get; }

    /// <summary>Whether the equaliser is currently bracketed at double the bus rate.</summary>
    bool EqualiserOversampled { get; }

    /// <summary>
    ///     Whether the sink currently holds the device exclusively. False both when none was asked for and
    ///     when one was asked for and refused — the caller wants to know what is true, and a refusal is an
    ///     ordinary outcome rather than an error to be surfaced separately.
    /// </summary>
    bool ExclusiveOutputHeld { get; }

    /// <summary>
    ///     Raised once the pipeline is actually running at a new format, not when one is asked for. Covers
    ///     either format moving — a pinned output holds still while the bus follows each track, and a
    ///     readout that only heard about the output would never learn a track had changed.
    /// </summary>
    event Action? FormatChanged;

    /// <summary>
    ///     Apply the output settings as one change: the rate to pin, and whether the chain should be
    ///     bit-perfect — which is a change of which elements the pipeline contains, not of their settings.
    /// </summary>
    void ApplyOutputSettings(int fixedOutputRate, bool bitPerfect);

    /// <summary>
    ///     Open the audio device exclusively at this rate, or shared when zero. The route to a chosen rate
    ///     on platforms whose device rate an application cannot write — see
    ///     <see cref="AudioDeviceRateControl.RequiresExclusiveOutput" />.
    /// </summary>
    void SetExclusiveOutput(int sampleRate);

    /// <summary>
    ///     Open the audio device again, so the sink re-resolves whichever device the platform now calls the
    ///     default.
    ///     <para>
    ///         A sink binds to the device it resolved when it opened and never asks again: plug a monitor
    ///         back in and the system default moves, but the sink carries on feeding the device it started
    ///         with. Unplugging happens to work only because the device dying is an error the pipeline
    ///         recovers from — plugging in is silent, so nothing puts it right until the app restarts.
    ///     </para>
    ///     <para>
    ///         Costs a brief gap in whatever is playing, so it is asked for only when the device the
    ///         platform calls default has actually changed — see <see cref="IOutputDeviceRate.CurrentDeviceId" />.
    ///         An output routed to an explicitly named device ignores it: that pin is the caller's
    ///         instruction, not a default to be followed.
    ///     </para>
    /// </summary>
    void ReopenOutputDevice();
}

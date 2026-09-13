// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
    ///     Raised once the pipeline is actually running at a new format, not when one is asked for. Covers
    ///     either format moving — a pinned output holds still while the bus follows each track, and a
    ///     readout that only heard about the output would never learn a track had changed.
    /// </summary>
    event Action? FormatChanged;

    void ApplyOutputSettings(int fixedOutputRate);

    /// <summary>
    ///     Open the audio device exclusively at this rate, or shared when zero. The route to a chosen rate
    ///     on platforms whose device rate an application cannot write — see
    ///     <see cref="AudioDeviceRateControl.RequiresExclusiveOutput" />.
    /// </summary>
    void SetExclusiveOutput(int sampleRate);

}

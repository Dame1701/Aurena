// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core;

/// <summary>
///     The shape of a raw PCM stream: how many frames a second, how many channels, and how each sample is
///     encoded. Carried by every <see cref="IPcmSampleProvider" /> and by the bridge that mixes them, so the
///     byte arithmetic (block sizes, byte↔time conversion, mix strides) is derived from one description
///     instead of the constants that used to be spelled out at each site.
/// </summary>
public readonly record struct PcmFormat(int SampleRate, int ChannelCount, PcmSampleFormat SampleFormat)
{
    /// <summary>Bytes one sample of one channel occupies.</summary>
    public int BytesPerSample => SampleFormat.BytesPerSample();

    /// <summary>Bytes one frame (one sample across every channel) occupies.</summary>
    public int BytesPerFrame => BytesPerSample * ChannelCount;

    /// <summary>Bytes one second of this stream occupies.</summary>
    public int BytesPerSecond => BytesPerFrame * SampleRate;

    /// <summary>
    ///     Whether this is a stream the PCM path can actually carry. A zero or negative rate/channel count
    ///     comes from an un-prerolled decoder that has not negotiated yet, and must not be used to size a
    ///     buffer or reconfigure the bridge.
    /// </summary>
    public bool IsValid => SampleRate > 0 && ChannelCount > 0;

    /// <summary>
    ///     The rate the bus runs at before any track has told it otherwise — CD rate, because it is the one
    ///     every output device supports and the commonest rate in a real library, so the first track of a
    ///     session usually needs no reconfigure at all.
    /// </summary>
    public const int DefaultSampleRate = 44100;

    /// <summary>Stereo float at the given rate — the shape of the internal bus at any rate.</summary>
    public static PcmFormat StereoFloat(int sampleRate) => new(sampleRate, 2, PcmSampleFormat.F32Le);

    /// <summary>The bus format a freshly constructed bridge starts at.</summary>
    public static PcmFormat DefaultBus => StereoFloat(DefaultSampleRate);

    /// <summary>The GStreamer <c>audio/x-raw</c> caps string describing this stream.</summary>
    public string ToCaps()
        => $"audio/x-raw,format={SampleFormat.ToGStreamerFormat()},rate={SampleRate},channels={ChannelCount},layout=interleaved";

    public override string ToString()
        => $"{SampleRate} Hz, {ChannelCount} ch, {SampleFormat.ToGStreamerFormat()}";
}

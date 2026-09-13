// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core;

/// <summary>
///     The sample encodings the PCM path can carry. Named after the GStreamer raw-audio format strings
///     they map to, so a caps string is built from the enum rather than a literal.
/// </summary>
public enum PcmSampleFormat
{
    /// <summary>Signed 16-bit little-endian — what the retro mixer renders and what most decoders default to.</summary>
    S16Le,

    /// <summary>Signed 32-bit little-endian.</summary>
    S32Le,

    /// <summary>
    ///     32-bit float little-endian. The internal bus format: audioconvert, equalizer-10bands and volume
    ///     all work in float internally, so carrying float end-to-end removes a quantise-per-stage round trip
    ///     and lets the mix and gain maths run without clipping intermediates.
    /// </summary>
    F32Le
}

public static class PcmSampleFormatExtensions
{
    /// <summary>Bytes one sample of this format occupies (per channel).</summary>
    public static int BytesPerSample(this PcmSampleFormat format) => format switch
    {
        PcmSampleFormat.S16Le => sizeof(short),
        PcmSampleFormat.S32Le => sizeof(int),
        PcmSampleFormat.F32Le => sizeof(float),
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown PCM sample format")
    };

    /// <summary>The GStreamer <c>audio/x-raw</c> <c>format=</c> token for this encoding.</summary>
    public static string ToGStreamerFormat(this PcmSampleFormat format) => format switch
    {
        PcmSampleFormat.S16Le => "S16LE",
        PcmSampleFormat.S32Le => "S32LE",
        PcmSampleFormat.F32Le => "F32LE",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown PCM sample format")
    };

    /// <summary>
    ///     The encoding a GStreamer <c>format=</c> token names, or null when it is one the PCM path does not
    ///     carry. Used to read back what a decoder actually negotiated.
    /// </summary>
    public static PcmSampleFormat? FromGStreamerFormat(string? token) => token switch
    {
        "S16LE" => PcmSampleFormat.S16Le,
        "S32LE" => PcmSampleFormat.S32Le,
        "F32LE" => PcmSampleFormat.F32Le,
        _ => null
    };
}

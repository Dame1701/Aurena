// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

    /// <summary>Signed 24-bit little-endian, packed three bytes to a sample.</summary>
    S24Le,

    /// <summary>Signed 24-bit little-endian carried in four bytes — what a FLAC decoder emits for 24-bit.</summary>
    S24_32Le,

    /// <summary>Signed 32-bit little-endian.</summary>
    S32Le,

    /// <summary>
    ///     32-bit float little-endian. The internal bus format: audioconvert, equalizer-10bands and volume
    ///     all work in float internally, so carrying float end-to-end removes a quantise-per-stage round trip
    ///     and lets the mix and gain maths run without clipping intermediates.
    /// </summary>
    F32Le,

    /// <summary>64-bit float little-endian.</summary>
    F64Le
}

public static class PcmSampleFormatExtensions
{
    /// <summary>Bytes one sample of this format occupies (per channel).</summary>
    public static int BytesPerSample(this PcmSampleFormat format) => format switch
    {
        PcmSampleFormat.S16Le => sizeof(short),
        PcmSampleFormat.S24Le => 3,
        PcmSampleFormat.S24_32Le => sizeof(int),
        PcmSampleFormat.S32Le => sizeof(int),
        PcmSampleFormat.F32Le => sizeof(float),
        PcmSampleFormat.F64Le => sizeof(double),
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown PCM sample format")
    };

    /// <summary>
    ///     How many bits of a sample actually carry signal, which is not always the width of the container
    ///     it travels in: <see cref="PcmSampleFormat.S24_32Le" /> is 24 bits carried in four bytes, and
    ///     calling that 32-bit overstates a 24-bit file by a third. Use this wherever a depth is being
    ///     <i>reported</i>; use <see cref="BytesPerSample" /> wherever bytes are being counted.
    /// </summary>
    public static int SignificantBits(this PcmSampleFormat format) => format switch
    {
        PcmSampleFormat.S16Le => 16,
        PcmSampleFormat.S24Le => 24,
        PcmSampleFormat.S24_32Le => 24,
        PcmSampleFormat.S32Le => 32,
        PcmSampleFormat.F32Le => 32,
        PcmSampleFormat.F64Le => 64,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown PCM sample format")
    };

    /// <summary>Whether samples are floating point, which a bit depth alone does not say.</summary>
    public static bool IsFloat(this PcmSampleFormat format)
        => format is PcmSampleFormat.F32Le or PcmSampleFormat.F64Le;

    /// <summary>The GStreamer <c>audio/x-raw</c> <c>format=</c> token for this encoding.</summary>
    public static string ToGStreamerFormat(this PcmSampleFormat format) => format switch
    {
        PcmSampleFormat.S16Le => "S16LE",
        PcmSampleFormat.S24Le => "S24LE",
        PcmSampleFormat.S24_32Le => "S24_32LE",
        PcmSampleFormat.S32Le => "S32LE",
        PcmSampleFormat.F32Le => "F32LE",
        PcmSampleFormat.F64Le => "F64LE",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown PCM sample format")
    };

    /// <summary>
    ///     The encoding a GStreamer <c>format=</c> token names, or null when it is one the PCM path does not
    ///     carry. Used to read back what a decoder actually negotiated.
    /// </summary>
    public static PcmSampleFormat? FromGStreamerFormat(string? token) => token switch
    {
        "S16LE" => PcmSampleFormat.S16Le,
        "S24LE" => PcmSampleFormat.S24Le,
        "S24_32LE" => PcmSampleFormat.S24_32Le,
        "S32LE" => PcmSampleFormat.S32Le,
        "F32LE" => PcmSampleFormat.F32Le,
        "F64LE" => PcmSampleFormat.F64Le,
        _ => null
    };
}

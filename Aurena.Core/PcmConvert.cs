// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;

namespace Aurena.Core;

/// <summary>
///     Sample-encoding conversions for providers that render in one format but must hand the bus another.
///     The retro engine is the case that needs it: the NostalgicPlayer mixer sums into <c>int[]</c> and
///     converts down to signed 16-bit at its own boundary, so its output has to be widened to the bus's
///     float before the bridge sees it.
/// </summary>
public static class PcmConvert
{
    // Signed 16-bit full scale. Dividing by 32768 (not 32767) keeps the mapping symmetric and makes
    // short.MinValue land exactly on -1.0; the positive peak reaches 32767/32768, which is inaudible and
    // is the conversion every audio toolkit uses for the same reason.
    private const float S16Scale = 1f / 32768f;

    /// <summary>
    ///     Widen an interleaved S16LE block to interleaved F32LE in the range [-1, 1]. A trailing odd byte
    ///     (a block that is not a whole number of 16-bit samples) is dropped rather than read past.
    /// </summary>
    public static byte[] S16LeToF32Le(byte[] source)
    {
        if (source.Length < sizeof(short))
        {
            return [];
        }

        var samples = MemoryMarshal.Cast<byte, short>(source.AsSpan());
        var output = new byte[samples.Length * sizeof(float)];
        var floats = MemoryMarshal.Cast<byte, float>(output.AsSpan());

        for (var i = 0; i < samples.Length; i++)
        {
            floats[i] = samples[i] * S16Scale;
        }

        return output;
    }
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
///     The output stage both AY drivers share: level and stereo width on the chip's interleaved float buffer,
///     then conversion into the host's 16-bit left/right channel buffers. Shared so <c>.ay</c> and <c>.psg</c>
///     sound identical at the same settings — they differ only in where the register values came from.
/// </summary>
internal static class AyOutputMix
{
    /// <summary>
    ///     Scales the AY output and adjusts its stereo width via mid/side: 0 = mono (as the real Spectrum was),
    ///     1 = the emulator's full ABC panning.
    /// </summary>
    public static void ApplyVolumeAndStereo(float[] buffer, int sampleFrames, float volume, float stereoSeparation)
    {
        for (var i = 0; i < sampleFrames; i++)
        {
            var l = buffer[i * 2] * volume;
            var r = buffer[i * 2 + 1] * volume;
            var mid = (l + r) * 0.5f;
            var side = (l - r) * 0.5f * stereoSeparation;
            buffer[i * 2] = mid + side;
            buffer[i * 2 + 1] = mid - side;
        }
    }

    /// <summary>De-interleaves the float buffer into the 16-bit channel buffers the host plays.</summary>
    public static void WritePcm16(float[] buffer, int sampleFrames, short[] left, short[] right)
    {
        for (var i = 0; i < sampleFrames; i++)
        {
            left[i] = ToPcm16(buffer[i * 2]);
            right[i] = ToPcm16(buffer[i * 2 + 1]);
        }
    }

    private static short ToPcm16(float sample) =>
        (short)Math.Clamp(sample * 32767f, short.MinValue, short.MaxValue);
}

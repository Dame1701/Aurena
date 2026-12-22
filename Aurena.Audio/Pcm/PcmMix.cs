// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using Aurena.Core;
using Array = System.Array;

namespace Aurena.Audio.Pcm;

// Sample math driving the PCM bridge's crossfade path: aligning two co-playing streams to a common
// block, mixing them, and applying the pre-EQ loudness gain. Pulled out of GStreamerPcmBridge so the
// arithmetic is exercisable without a live GStreamer pipeline.
//
// The bus carries F32LE (see PcmSampleFormat.F32Le), so the mix and gain are plain float multiplies over
// a reinterpreted span. That removes the quantise-per-operation the old S16 byte math imposed: mixing two
// streams and then applying loudness gain used to round twice and clamp to short range in between, so a
// fade through a boosted track clipped at the mix even when the final level was well under full scale.
// Float has no such intermediate ceiling; the one clamp that remains is at the very end of ApplyGain,
// bounding the signal to [-1, 1] before it reaches the pipeline.
internal static class PcmMix
{
    // Grow `head` to at least `blockBytes` by pulling further chunks from `provider`, carrying any
    // surplus beyond the block into `leftover` for the next callback (and consuming any surplus left
    // there last time first). Keeps a fine-grained provider sample-aligned with a coarse co-playing
    // one during a crossfade. Stops short if the stream ends or momentarily has nothing buffered —
    // the mix tolerates a short block, and the next callback resumes from the leftover.
    internal static byte[] FitToBlock(IPcmSampleProvider provider, byte[] head, ref bool ended,
        ref byte[] leftover, int blockBytes)
    {
        var block = leftover.Length > 0 ? Concat(leftover, head) : head;
        leftover = [];

        while (block.Length < blockBytes && !ended)
        {
            var (more, moreEnded) = provider.FillBuffer();
            ended |= moreEnded;
            if (more.Length == 0)
            {
                break;
            }

            block = Concat(block, more);
        }

        if (block.Length > blockBytes)
        {
            leftover = block[blockBytes..];
            block = block[..blockBytes];
        }

        return block;
    }

    // Mix two F32LE blocks by their fade factors. The blocks may differ in length — a stream that ended
    // mid-block contributes silence for the remainder rather than truncating the mix.
    internal static byte[] MixF32Le(byte[] primary, float primaryFactor, byte[] fade, float fadeFactor)
    {
        var sampleCount = Math.Max(primary.Length, fade.Length) / sizeof(float);
        var output = new byte[sampleCount * sizeof(float)];

        var primarySamples = AsFloats(primary);
        var fadeSamples = AsFloats(fade);
        var outputSamples = AsFloats(output);

        for (var i = 0; i < sampleCount; i++)
        {
            var primarySample = i < primarySamples.Length ? primarySamples[i] : 0f;
            var fadeSample = i < fadeSamples.Length ? fadeSamples[i] : 0f;
            outputSamples[i] = primarySample * primaryFactor + fadeSample * fadeFactor;
        }

        return output;
    }

    // Scale a block in place by a linear gain. The bridge's pre-EQ stage — the user's fader is a pipeline
    // element downstream of the spectrum tap, not a multiply here, so nothing on this path is allowed to
    // depend on the volume setting. The clamp to [-1, 1] is the single place the float bus is bounded:
    // downstream elements expect normalised float, and a boosted gain on an already-hot master would
    // otherwise hand them out-of-range samples.
    internal static void ApplyGain(byte[] data, float gain)
    {
        if (gain <= 0f)
        {
            Array.Clear(data);
            return;
        }

        if (Math.Abs(gain - 1f) < 0.001f)
        {
            return;
        }

        var samples = AsFloats(data);
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = Math.Clamp(samples[i] * gain, -1f, 1f);
        }
    }

    // Reinterpret a PCM byte block as the floats it holds. The bus is F32LE and every architecture Aurena
    // targets is little-endian, so the bytes are already in float layout — no per-sample decode needed.
    // A trailing partial sample (a block whose length is not a multiple of 4) is excluded rather than
    // read past: MemoryMarshal.Cast truncates to whole elements.
    private static Span<float> AsFloats(byte[] data)
        => MemoryMarshal.Cast<byte, float>(data.AsSpan());

    private static byte[] Concat(byte[] first, byte[] second)
    {
        var result = new byte[first.Length + second.Length];
        Array.Copy(first, 0, result, 0, first.Length);
        Array.Copy(second, 0, result, first.Length, second.Length);
        return result;
    }
}

// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Array = System.Array;

namespace Aurena.Audio.Pcm;

// Stateless S16LE sample math driving the PCM bridge's crossfade path: aligning two co-playing
// streams to a common block, mixing them, and applying the pre-EQ loudness gain. Pulled out of
// GStreamerPcmBridge so the arithmetic is exercisable without a live GStreamer pipeline.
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

    internal static byte[] MixS16Le(byte[] primary, float primaryFactor, byte[] fade, float fadeFactor)
    {
        var sampleCount = Math.Max(primary.Length, fade.Length) / 2;
        var output = new byte[sampleCount * 2];

        for (var i = 0; i < sampleCount; i++)
        {
            var byteIndex = i * 2;

            var primarySample = 0;
            if (byteIndex + 1 < primary.Length)
            {
                primarySample = (short)(primary[byteIndex] | primary[byteIndex + 1] << 8);
            }

            var fadeSample = 0;
            if (byteIndex + 1 < fade.Length)
            {
                fadeSample = (short)(fade[byteIndex] | fade[byteIndex + 1] << 8);
            }

            var mixed = (int)(primarySample * primaryFactor + fadeSample * fadeFactor);
            var clamped = (short)Math.Clamp(mixed, short.MinValue, short.MaxValue);

            output[byteIndex] = (byte)(clamped & 0xFF);
            output[byteIndex + 1] = (byte)(clamped >> 8 & 0xFF);
        }

        return output;
    }

    // Scale a block in place by a linear gain. The bridge's pre-EQ stage — the user's fader is a pipeline
    // element downstream of the spectrum tap, not a multiply here, so nothing on this path is allowed to
    // depend on the volume setting.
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

        for (var i = 0; i < data.Length - 1; i += 2)
        {
            var sample = (short)(data[i] | data[i + 1] << 8);
            var scaled = (short)Math.Clamp((int)(sample * gain), short.MinValue, short.MaxValue);
            data[i] = (byte)(scaled & 0xFF);
            data[i + 1] = (byte)(scaled >> 8 & 0xFF);
        }
    }

    private static byte[] Concat(byte[] first, byte[] second)
    {
        var result = new byte[first.Length + second.Length];
        Array.Copy(first, 0, result, 0, first.Length);
        Array.Copy(second, 0, result, first.Length, second.Length);
        return result;
    }
}